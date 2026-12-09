namespace ACLPlugins.Data.Operations;

/// <summary>A complete owned field snapshot, never an implicitly sealed empty navigation.</summary>
public sealed record SelectionFieldSnapshot(IReadOnlyList<object> Rows, bool Complete);
