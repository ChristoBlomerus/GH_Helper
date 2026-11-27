namespace UnityEngine;

public sealed class SerializeField : Attribute { }

public static class Application
{
    public static string persistentDataPath => Path.Combine(Path.GetTempPath(), "gh-oracle-persistent");
    public static string streamingAssetsPath => Path.Combine(Path.GetTempPath(), "gh-oracle-streaming");
}

public static class Cursor { public static bool visible { get; set; } }

public static class Debug
{
    public static readonly List<string> Messages = new();
    private static void Add(string level, object message) { lock (Messages) Messages.Add(level + ": " + message); }
    public static void Log(object message) => Add("log", message);
    public static void Log(object message, Object context) => Add("log", message);
    public static void LogWarning(object message) => Add("warn", message);
    public static void LogWarning(object message, Object context) => Add("warn", message);
    public static void LogError(object message) => Add("error", message);
    public static void LogError(object message, Object context) => Add("error", message);
    public static void LogException(Exception exception) => Add("exception", exception);
    public static void LogException(Exception exception, Object context) => Add("exception", exception);
}

public static class Mathf
{
    public static int Max(int a, int b) => Math.Max(a, b);
    public static float Max(float a, float b) => Math.Max(a, b);
    public static int Max(params int[] values) => values.Max();
    public static float Max(params float[] values) => values.Max();
    public static int Min(int a, int b) => Math.Min(a, b);
    public static float Min(float a, float b) => Math.Min(a, b);
    public static int Min(params int[] values) => values.Min();
    public static float Min(params float[] values) => values.Min();
}

public class Object
{
    public virtual string name { get; set; }
    public static void Destroy(Object obj) { }
    public static void Destroy(Object obj, float t) { }
    public static implicit operator bool(Object exists) => !ReferenceEquals(exists, null);
    public static bool operator ==(Object x, Object y) => ReferenceEquals(x, y);
    public static bool operator !=(Object x, Object y) => !ReferenceEquals(x, y);
    public override bool Equals(object other) => ReferenceEquals(this, other);
    public override int GetHashCode() => base.GetHashCode();
}

public struct Vector2
{
    public float x;
    public float y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public Vector2 normalized { get { var m = MathF.Sqrt(x * x + y * y); return m > 1e-5f ? new Vector2(x / m, y / m) : new Vector2(0, 0); } }
    public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0);
    public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
}

public struct Vector3
{
    public float x;
    public float y;
    public float z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    public static Vector3 zero => new Vector3(0, 0, 0);
}
