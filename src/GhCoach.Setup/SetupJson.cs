using System.Text.Json.Serialization;

namespace GhCoach.Setup;

/// <summary>Source-generated JSON for everything the setup code reads or writes.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, WriteIndented = false)]
[JsonSerializable(typeof(SetupResult))]
[JsonSerializable(typeof(ModStatus))]
[JsonSerializable(typeof(BundleInfo))]
[JsonSerializable(typeof(InstallManifest))]
internal sealed partial class SetupJson : JsonSerializerContext;
