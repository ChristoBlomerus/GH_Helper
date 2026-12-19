using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace GhCoach.Contracts;

/// <summary>
/// Writes an object's public properties and fields as one line of JSON, by reflection. The plugin uses it on the game's
/// event objects, whose types it deliberately doesn't reference, so a game patch can't break compilation.
/// </summary>
/// <remarks>
/// Only plain values are written: strings, numbers, booleans, enums (by name) and lists of those, and three of the game's value types in a
/// fixed shape (a hex, a condition, a push; see <see cref="TryFormatShape"/>). Other nulls and nested objects are
/// skipped, as are lists that fail while being read. <c>$type</c> carries the object's type name.
/// Read-only by construction: fields are read, but a property is read only when it is an auto-property (<c>{ get; set; }</c>),
/// whose getter just returns a field. Computed properties and lazy sequences can run game code, so they are never invoked.
/// </remarks>
public static class ObjectSnapshot
{
    public const int MaxListItems = 64;

    /// <param name="exclude">Names of members to leave out, for example fields that reveal hidden information.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    public static string ToJson(object source, Func<string, bool>? exclude = null)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));

        var type = source.GetType();
        var json = new StringBuilder("{\"$type\":");
        AppendString(json, type.Name);
        foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance))
        {
            if (exclude?.Invoke(member.Name) == true || !TryRead(member, source, out var value))
                continue;
            if (!TryFormat(value, out var text))
                continue;
            json.Append(',');
            AppendString(json, member.Name);
            json.Append(':').Append(text);
        }
        return json.Append('}').ToString();
    }

    private static bool TryRead(MemberInfo member, object source, out object? value)
    {
        value = null;
        try
        {
            switch (member)
            {
                case PropertyInfo { CanRead: true } property when property.GetIndexParameters().Length == 0 && IsAutoProperty(property):
                    value = property.GetValue(source);
                    return true;
                case FieldInfo field:
                    value = field.GetValue(source);
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception ex) when (ex is TargetInvocationException or InvalidOperationException or NotSupportedException)
        {
            return false; // a getter that needs state we don't have: skip it rather than lose the whole event
        }
    }

    /// <summary>True when the compiler generated the getter, so it only returns a backing field.</summary>
    private static bool IsAutoProperty(PropertyInfo property) =>
        property.GetGetMethod()?.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>() != null;

    private static bool TryFormat(object? value, out string text)
    {
        text = string.Empty;
        if (value is null)
            return false;
        if (TryFormatScalar(value, out var scalar))
        {
            text = scalar;
            return true;
        }
        if (TryFormatShape(value, out var shaped))
        {
            text = shaped;
            return true;
        }
        // Only real collections: a lazy sequence would run game code while being read.
        if (value is ICollection items && value is not string)
        {
            try
            {
                return TryFormatList(items, out text);
            }
            catch (InvalidOperationException)
            {
                text = string.Empty; // the game changed the list from another thread while we read it
                return false;
            }
        }
        return false;
    }

    private static bool TryFormatList(IEnumerable items, out string text)
    {
        var builder = new StringBuilder("[");
        var count = 0;
        foreach (var item in items)
        {
            if (count == MaxListItems)
                break;
            if (item is null || !(TryFormatScalar(item, out var element) || TryFormatShape(item, out element)))
            {
                text = string.Empty;
                return false; // a list of objects is not a plain list
            }
            if (count++ > 0)
                builder.Append(',');
            builder.Append(element);
        }
        text = builder.Append(']').ToString();
        return true;
    }

    /// <summary>
    /// The game's few value types that are written in a fixed shape (docs/phase-4-plan.md §4c, decision 6): a hex as <c>[x,y]</c>, a condition
    /// by its name, and a push as <c>[distance,[fromX,fromY],[toX,toY]]</c>. Positions and conditions are on the table for everyone. A pushed
    /// figure's name could be a player's, so it is never written. Matched by type name, because the plugin doesn't reference the game's types.
    /// </summary>
    private static bool TryFormatShape(object value, out string text)
    {
        text = string.Empty;
        switch (value.GetType().Name)
        {
            case "TileIndex":
                return TryFormatTile(value, out text);
            case "NegativeConditionPair":
                return ReadMember(value, "NegativeCondition") is Enum condition && TryFormatScalar(condition, out text);
            case "PushedActorStats":
                return TryFormatPush(value, out text);
            default:
                return false;
        }
    }

    private static bool TryFormatTile(object tile, out string text)
    {
        text = string.Empty;
        if (!(ReadMember(tile, "X") is int x) || !(ReadMember(tile, "Y") is int y))
            return false;
        text = "[" + x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture) + "]";
        return true;
    }

    /// <summary>A push without its target's name; a hex that can't be read is <c>null</c>, so the distance still counts.</summary>
    private static bool TryFormatPush(object push, out string text)
    {
        text = string.Empty;
        if (!(ReadMember(push, "DistanceMoved") is int distance))
            return false;
        text = "[" + distance.ToString(CultureInfo.InvariantCulture) + "," + TileOrNull(ReadMember(push, "MovedFromPoint")) + "," + TileOrNull(ReadMember(push, "MovedToPoint")) + "]";
        return true;
    }

    private static string TileOrNull(object? tile) => tile != null && TryFormatTile(tile, out var text) ? text : "null";

    /// <summary>A public field or auto-property by name, read by the same rules as <see cref="ToJson"/>; null when it isn't there or can't be read.</summary>
    private static object? ReadMember(object source, string name)
    {
        try
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            var member = (MemberInfo?)source.GetType().GetField(name, flags) ?? source.GetType().GetProperty(name, flags);
            return member != null && TryRead(member, source, out var value) ? value : null;
        }
        catch (AmbiguousMatchException)
        {
            return null;
        }
    }

    private static bool TryFormatScalar(object value, out string text)
    {
        switch (value)
        {
            case string s:
                var quoted = new StringBuilder();
                AppendString(quoted, s);
                text = quoted.ToString();
                return true;
            case bool b:
                text = b ? "true" : "false";
                return true;
            case Enum e:
                var named = new StringBuilder();
                AppendString(named, e.ToString());
                text = named.ToString();
                return true;
            case double d:
                text = double.IsNaN(d) || double.IsInfinity(d) ? "null" : d.ToString("R", CultureInfo.InvariantCulture);
                return true;
            case float f:
                text = float.IsNaN(f) || float.IsInfinity(f) ? "null" : f.ToString("R", CultureInfo.InvariantCulture);
                return true;
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal:
                text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null";
                return true;
            default:
                text = string.Empty;
                return false;
        }
    }

    /// <summary>The JSON string literal for <paramref name="value"/>, escaped.</summary>
    public static string Quote(string value)
    {
        if (value is null)
            throw new ArgumentNullException(nameof(value));
        var json = new StringBuilder();
        AppendString(json, value);
        return json.ToString();
    }

    private static void AppendString(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': json.Append("\\\""); break;
                case '\\': json.Append("\\\\"); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                case < ' ': json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture)); break;
                default: json.Append(c); break;
            }
        }
        json.Append('"');
    }
}
