namespace BuildingBlocks.Messaging;

/// <summary>
///     Configuración del broker de mensajería compartida por los servicios que
///     publican o consumen mensajes. Los valores viven en la sección
///     <c>Messaging</c> de la configuración: en desarrollo en <c>appsettings.json</c>
///     (localhost), en producción en las variables de entorno del compose
///     (<c>rabbitmq://rabbitmq</c>).
/// </summary>
public sealed class MessagingSettings {
    /// <summary>Sección de configuración de la que se leen los valores.</summary>
    public const string SectionName = "Messaging";

    /// <summary>URI del broker (p.ej. <c>rabbitmq://localhost</c> o <c>rabbitmq://rabbitmq</c>).</summary>
    public string Host { get; init; } = string.Empty;

    /// <summary>Usuario AMQP (<c>RABBITMQ_DEFAULT_USER</c> del contenedor).</summary>
    public string Username { get; init; } = "guest";

    /// <summary>Contraseña AMQP (<c>RABBITMQ_DEFAULT_PASS</c> del contenedor).</summary>
    public string Password { get; init; } = "guest";
}
