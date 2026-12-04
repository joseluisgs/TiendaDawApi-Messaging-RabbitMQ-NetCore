namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Comando: solicita el borrado de un fichero subido en Storage.
///     Sustituye al <c>storageApi.DeleteAsync(url)</c> por Refit (P3) —
///     fire-and-forget: el emisor no espera ni necesita que Storage esté vivo.
/// </summary>
public sealed record BorrarArchivo(string Url);
