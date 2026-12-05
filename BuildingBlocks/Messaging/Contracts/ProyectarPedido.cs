namespace BuildingBlocks.Messaging.Contracts;

/// <summary>
///     Artículo del pedido dentro de <see cref="ProyectarPedido" /> (Fase B · B2).
/// </summary>
/// <param name="ProductoId">Producto comprado.</param>
/// <param name="NombreProducto">Nombre congelado en el momento de la compra.</param>
/// <param name="Cantidad">Unidades.</param>
/// <param name="Precio">Precio unitario (decimal, sin casts).</param>
/// <param name="Subtotal">Precio × cantidad.</param>
public sealed record ProyectarPedidoItem(
    long ProductoId,
    string NombreProducto,
    int Cantidad,
    decimal Precio,
    decimal Subtotal);

/// <summary>
///     Dirección de envío del pedido (Fase B · B2).
/// </summary>
/// <param name="Calle">Calle.</param>
/// <param name="Numero">Número.</param>
/// <param name="Ciudad">Ciudad.</param>
/// <param name="Provincia">Provincia.</param>
/// <param name="Pais">País.</param>
/// <param name="CodigoPostal">Código postal.</param>
public sealed record ProyectarPedidoDireccion(
    string? Calle,
    string? Numero,
    string? Ciudad,
    string? Provincia,
    string? Pais,
    string? CodigoPostal);

/// <summary>
///     Destinatario del pedido (Fase B · B2).
/// </summary>
/// <param name="NombreCompleto">Nombre completo.</param>
/// <param name="Email">Email de contacto.</param>
/// <param name="Telefono">Teléfono.</param>
/// <param name="Direccion">Dirección de entrega.</param>
public sealed record ProyectarPedidoDestinatario(
    string? NombreCompleto,
    string? Email,
    string? Telefono,
    ProyectarPedidoDireccion? Direccion);

/// <summary>
///     Estado completo de un pedido publicado por <b>orders</b> para que GraphQL
///     (y en fases siguientes statistics) mantengan su PROPIA copia
///     (Fase B · B2).
///     🎓 <b>Event-carried state transfer</b>: el mensaje lleva TODO lo que la
///     query necesita (destinatario, items con su nombre congelado, total,
///     estado) para que el agregador no vuelva a preguntarle a orders.
///     🎓 El id es el <c>ObjectId</c> de Mongo en formato string: la proyección
///     conserva la clave tal cual llega, sin traducirla.
///     🎓 Alta, modificación y borrado lógico publican el MISMO contrato
///     (el consumidor hace <c>upsert</c>); la semilla de orders TAMBIÉN lo
///     publica, porque crear datos directamente en la BD no dispara eventos
///     (mismo criterio que el <c>ProductoReadSeeder</c> de catalog).
/// </summary>
/// <param name="Id">Identificador del pedido (ObjectId de Mongo).</param>
/// <param name="UserId">Usuario dueño del pedido (clave de identity).</param>
/// <param name="Destinatario">Quién recibe el paquete; null si no trae datos.</param>
/// <param name="Items">Artículos del pedido (nombre congelado en la compra).</param>
/// <param name="Total">Suma de subtotales.</param>
/// <param name="Estado">PENDIENTE · PROCESANDO · ENVIADO · ENTREGADO · CANCELADO.</param>
/// <param name="DireccionEnvio">Dirección en texto plano (legacy).</param>
/// <param name="IsDeleted">Borrado lógico: true = no aparece en los listados.</param>
/// <param name="CreatedAt">Alta del pedido (UTC).</param>
/// <param name="UpdatedAt">Última modificación (UTC).</param>
public sealed record ProyectarPedido(
    string Id,
    long UserId,
    ProyectarPedidoDestinatario? Destinatario,
    IReadOnlyList<ProyectarPedidoItem> Items,
    decimal Total,
    string Estado,
    string? DireccionEnvio,
    bool IsDeleted,
    DateTime CreatedAt,
    DateTime UpdatedAt);
