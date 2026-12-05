using Microsoft.EntityFrameworkCore;

namespace TiendaApi.Api.Data;

/// <summary>
///     Fila de la PROYECCIÓN de productos en <c>graphql_db</c> (Fase B · B1).
///     🎓 Es una copia propia de los datos de <b>catalog</b>: el BFF deja de
///     llamar por Refit para leer y pasa a leer su propia base de datos, que se
///     mantiene viva con los eventos <c>ProyectarProducto</c>.
///     🎓 La clave es el MISMO Id que en catalog (no genera identidad) porque la
///     proyección es un espejo: mismos ids, misma semántica de borrado lógico.
/// </summary>
public class ProductoProyeccion {
    /// <summary>Id espejo de catalog (no es identidad: llega en el evento).</summary>
    public long Id { get; set; }

    /// <summary>Nombre comercial.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Descripción larga.</summary>
    public string Descripcion { get; set; } = string.Empty;

    /// <summary>Precio (dinero = decimal de punta a punta).</summary>
    public decimal Precio { get; set; }

    /// <summary>Unidades en stock.</summary>
    public int Stock { get; set; }

    /// <summary>URL de la imagen (o la del fichero por defecto).</summary>
    public string? Imagen { get; set; }

    /// <summary>Id de la categoría a la que pertenece.</summary>
    public long CategoriaId { get; set; }

    /// <summary>Nombre de la categoría (desnormalizado en el evento).</summary>
    public string? CategoriaNombre { get; set; }

    /// <summary>Código del proveedor; null si no tiene.</summary>
    public string? ProveedorCodigo { get; set; }

    /// <summary>Nombre del proveedor; null si no tiene.</summary>
    public string? ProveedorNombre { get; set; }

    /// <summary>Borrado lógico: true = no aparece en los listados.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de categorías en <c>graphql_db</c>.</summary>
public class CategoriaProyeccion {
    /// <summary>Id espejo de catalog (no es identidad).</summary>
    public long Id { get; set; }

    /// <summary>Nombre visible.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Descripción opcional.</summary>
    public string? Descripcion { get; set; }

    /// <summary>Borrado lógico: true = no aparece en los listados.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
///     Fila de la PROYECCIÓN de proveedores en <c>graphql_db</c>.
///     🎓 GraphQL no expone proveedores hoy, pero el consumidor es el mismo que
///     el de statistics/backup: la tabla ya queda preparada y se llena con los
///     eventos (el backfill de arranque no la puebla: GraphQL no la consulta).
/// </summary>
public class ProveedorProyeccion {
    /// <summary>Clave natural del proveedor.</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Nombre comercial.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Descripción opcional.</summary>
    public string? Descripcion { get; set; }

    /// <summary>Persona o canal de contacto.</summary>
    public string? Contacto { get; set; }

    /// <summary>Borrado lógico.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de pedidos en <c>graphql_db</c> (Fase B · B2).</summary>
public class PedidoProyeccion {
    /// <summary>Id del pedido (ObjectId de Mongo en string; clave espejo).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Usuario dueño del pedido (para <c>misPedidos</c>).</summary>
    public long UserId { get; set; }

    /// <summary>Nombre del destinatario.</summary>
    public string? DestinatarioNombre { get; set; }

    /// <summary>Email del destinatario.</summary>
    public string? DestinatarioEmail { get; set; }

    /// <summary>Teléfono del destinatario.</summary>
    public string? DestinatarioTelefono { get; set; }

    /// <summary>Calle de entrega.</summary>
    public string? DireccionCalle { get; set; }

    /// <summary>Número de entrega.</summary>
    public string? DireccionNumero { get; set; }

    /// <summary>Ciudad de entrega.</summary>
    public string? DireccionCiudad { get; set; }

    /// <summary>Provincia de entrega.</summary>
    public string? DireccionProvincia { get; set; }

    /// <summary>País de entrega.</summary>
    public string? DireccionPais { get; set; }

    /// <summary>Código postal de entrega.</summary>
    public string? DireccionCodigoPostal { get; set; }

    /// <summary>Artículos del pedido (tabla hija).</summary>
    public List<PedidoItemProyeccion> Items { get; set; } = [];

    /// <summary>Total del pedido.</summary>
    public decimal Total { get; set; }

    /// <summary>Estado del pedido.</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Dirección en texto plano (legacy).</summary>
    public string? DireccionEnvio { get; set; }

    /// <summary>Borrado lógico: true = no aparece en los listados.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del pedido (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de un artículo del pedido (B2).</summary>
public class PedidoItemProyeccion {
    /// <summary>Id autogenerado (la fila es un espejo, no un dominio).</summary>
    public long Id { get; set; }

    /// <summary>FK al pedido proyectado.</summary>
    public string PedidoId { get; set; } = string.Empty;

    /// <summary>Producto comprado.</summary>
    public long ProductoId { get; set; }

    /// <summary>Nombre congelado en el momento de la compra.</summary>
    public string NombreProducto { get; set; } = string.Empty;

    /// <summary>Unidades.</summary>
    public int Cantidad { get; set; }

    /// <summary>Precio unitario.</summary>
    public decimal Precio { get; set; }

    /// <summary>Subtotal de la línea.</summary>
    public decimal Subtotal { get; set; }
}

/// <summary>
///     Base de datos de las proyecciones de GraphQL (Fase B · B1).
///     🎓 Primer servicio del agregador con BASE DE DATOS PROPIA: hasta ahora
///     GraphQL era un BFF puro que todo lo preguntaba por REST (R4). El motor
///     es el mismo PostgreSQL de siempre (<c>graphql_db</c>) y la BD la crea el
///     propio servicio con <c>EnsureCreated</c> (patrón de todo el repositorio,
///     sin migraciones versionadas).
/// </summary>
public class ProyeccionDbContext(DbContextOptions<ProyeccionDbContext> options)
    : DbContext(options) {
    /// <summary>Productos de catalog copiados aquí.</summary>
    public DbSet<ProductoProyeccion> Productos => Set<ProductoProyeccion>();

    /// <summary>Categorías de catalog copiadas aquí.</summary>
    public DbSet<CategoriaProyeccion> Categorias => Set<CategoriaProyeccion>();

    /// <summary>Proveedores de catalog copiados aquí.</summary>
    public DbSet<ProveedorProyeccion> Proveedores => Set<ProveedorProyeccion>();

    /// <summary>Pedidos de orders copiados aquí (B2).</summary>
    public DbSet<PedidoProyeccion> Pedidos => Set<PedidoProyeccion>();

    /// <summary>Artículos de los pedidos copiados aquí (B2).</summary>
    public DbSet<PedidoItemProyeccion> PedidoItems => Set<PedidoItemProyeccion>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder) {
        base.OnModelCreating(modelBuilder);

        // 🎓 Ids ESPEJO de catalog: llegan dentro del evento, así que la columna
        // NO es identidad (ValueGeneratedNever) — si lo fuera, PostgreSQL
        // generaría unos ids distintos y la proyección se desincronizaría.
        modelBuilder.Entity<ProductoProyeccion>(e => {
            e.ToTable("productos_proyeccion");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.IsDeleted);
            e.HasIndex(x => x.Nombre);
        });

        modelBuilder.Entity<CategoriaProyeccion>(e => {
            e.ToTable("categorias_proyeccion");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.IsDeleted);
            e.HasIndex(x => x.Nombre);
        });

        modelBuilder.Entity<ProveedorProyeccion>(e => {
            e.ToTable("proveedores_proyeccion");
            e.HasKey(x => x.Codigo);
            e.HasIndex(x => x.IsDeleted);
        });

        modelBuilder.Entity<PedidoProyeccion>(e => {
            e.ToTable("pedidos_proyeccion");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever(); // espejo del ObjectId
            e.HasIndex(x => x.UserId);                  // filtra misPedidos
            e.HasIndex(x => x.IsDeleted);
            e.HasMany(x => x.Items)
                .WithOne()
                .HasForeignKey(x => x.PedidoId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PedidoItemProyeccion>(e => {
            e.ToTable("pedido_items_proyeccion");
            e.HasKey(x => x.Id); // autogenerado: es una fila espejo, no un dominio
        });
    }
}
