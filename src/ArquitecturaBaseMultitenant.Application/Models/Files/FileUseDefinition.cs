namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Un tipo registrado puede acotar el tope que trae el dueño, por ejemplo el límite de Meta.</summary>
public sealed record FileUseDefinition(string Key, IReadOnlyDictionary<string, long?> Types, bool CreateImageThumbnail);
