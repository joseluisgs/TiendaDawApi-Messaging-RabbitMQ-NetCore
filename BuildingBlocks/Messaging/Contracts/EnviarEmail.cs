namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Comando: solicita el envío de un email a través del servicio Email.
///     Es el equivalente por bus del <c>EmailRequest(To, Subject, Body, IsHtml)</c>
///     que hoy viaja por Refit (P2): los campos son idénticos para que el mapeo
///     sea una línea.
/// </summary>
public sealed record EnviarEmail(string To, string Subject, string Body, bool IsHtml);
