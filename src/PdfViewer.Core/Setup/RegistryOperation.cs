namespace PdfViewer.Core.Setup;

/// <summary>
/// One step of a plan for the registry of the current user (decision 148): pure data, Core never touches the registry.
/// <see cref="Key"/> is relative to HKEY_CURRENT_USER, without a leading or trailing backslash.
/// </summary>
public abstract record RegistryOperation(string Key);

/// <summary>Creates the key if necessary and writes a string value (REG_SZ); an empty <paramref name="Name"/> is the default value.</summary>
public sealed record SetRegistryValue(string Key, string Name, string Data) : RegistryOperation(Key);

/// <summary>Deletes one value; the key and its other values stay.</summary>
public sealed record DeleteRegistryValue(string Key, string Name) : RegistryOperation(Key);

/// <summary>Deletes a key with everything below it. Only for keys that belong to the app alone.</summary>
public sealed record DeleteRegistryTree(string Key) : RegistryOperation(Key);

/// <summary>Deletes a key that holds neither values nor subkeys; a key with any content stays untouched.</summary>
public sealed record DeleteEmptyRegistryKey(string Key) : RegistryOperation(Key);
