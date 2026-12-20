using Microsoft.EntityFrameworkCore;

namespace TiendaApi.Api.Data;

/// <summary>
///     Fila de la PROYECCIÓN de productos en <c>statistics_db</c> (Fase B · B3).
///     🎓 Statistics pasa de pedir el catálogo por Refit en cada cálculo a leer
///     su propia copia, mantenida viva con los eventos
///     <c>Proyectar{Producto,Categoria,Proveedor}</c> que publica catalog.
///     🎓 A diferencia de la copia de GraphQL (que SIRVE los campos en sus
///     queries), aquí solo se proyectan los campos que cruza la calculadora:
///     el espejo de cada servicio refleja LO QUE CONSULTA. La clave es el MISMO
///     Id que en catalog (no genera identidad: llega en el evento).
/// </summary>
public class ProductoProyeccion {
    /// <summary>Id espejo de catalog (no es identidad: llega en el evento).</summary>
    public long Id { get; set; }

    /// <summary>Nombre comercial (lo usa el ranking y el inventario).</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Precio (dinero = decimal de punta a punta).</summary>
    public decimal Precio { get; set; }

    /// <summary>Unidades en stock (inventario y productos con stock bajo).</summary>
    public int Stock { get; set; }

    /// <summary>Id de la categoría a la que pertenece (cruce por categoría).</summary>
    public long CategoriaId { get; set; }

    /// <summary>Código del proveedor (cruce por proveedor); null si no tiene.</summary>
    public string? ProveedorCodigo { get; set; }

    /// <summary>Borrado lógico: true = solo cuenta en el total de borrados.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de categorías en <c>statistics_db</c>.</summary>
public class CategoriaProyeccion {
    /// <summary>Id espejo de catalog (no es identidad).</summary>
    public long Id { get; set; }

    /// <summary>Nombre visible (el desglose por categorías lo usa como clave).</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Borrado lógico: true = no aparece en los listados.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de proveedores en <c>statistics_db</c>.</summary>
public class ProveedorProyeccion {
    /// <summary>Clave natural del proveedor.</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Nombre comercial (aparece en el desglose por proveedores).</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Borrado lógico.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
///     Fila de la PROYECCIÓN de usuarios en <c>statistics_db</c> (slice pedidos
///     y usuarios). 🎓 Campos LEAN: solo los que cruzan las vistas (total de
///     usuarios, altas del periodo y el nombre del ranking de clientes) — la
///     contraseña nunca viaja en el evento ni vive aquí.
/// </summary>
public class UsuarioProyeccion {
    /// <summary>Id espejo de identity (no es identidad: llega en el evento).</summary>
    public long Id { get; set; }

    /// <summary>Nombre de usuario (clave del ranking de clientes).</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Correo electrónico (lo trae el evento por completitud).</summary>
    public string? Email { get; set; }

    /// <summary>Borrado lógico: true = fuera de los listados y del total.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta de la cuenta en identity (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en identity (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de pedidos en <c>statistics_db</c>.</summary>
public class PedidoProyeccion {
    /// <summary>Id espejo del ObjectId de orders (string, ValueGeneratedNever).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Comprador (cruce con la copia de usuarios).</summary>
    public long UserId { get; set; }

    /// <summary>Total del pedido (dinero = decimal).</summary>
    public decimal Total { get; set; }

    /// <summary>Estado del pedido (embudo de estados).</summary>
    public string Estado { get; set; } = string.Empty;

    /// <summary>Borrado lógico: la calculadora lo excluye de todo.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del pedido en orders (UTC): define la ventana.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en orders (UTC).</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>Líneas del pedido (se reemplazan enteras con cada evento).</summary>
    public List<PedidoItemProyeccion> Items { get; set; } = [];
}

/// <summary>Fila de una línea de pedido en la proyección.</summary>
public class PedidoItemProyeccion {
    /// <summary>Clave autogenerada de la fila espejo.</summary>
    public long Id { get; set; }

    /// <summary>Pedido al que pertenece (FK en cascada).</summary>
    public string PedidoId { get; set; } = string.Empty;

    /// <summary>Producto comprado.</summary>
    public long ProductoId { get; set; }

    /// <summary>Nombre congelado al comprar.</summary>
    public string NombreProducto { get; set; } = string.Empty;

    /// <summary>Unidades.</summary>
    public int Cantidad { get; set; }

    /// <summary>Precio unitario (decimal).</summary>
    public decimal Precio { get; set; }

    /// <summary>Subtotal de la línea (decimal).</summary>
    public decimal Subtotal { get; set; }
}

/// <summary>
///     Fila de la PROYECCIÓN de una serie de precios (Fase B · slice del
///     histórico). 🎓 <b>Append, no upsert</b>: cada punto es una fila nueva y
///     la clave compuesta (ProductoId, Fecha) es la que hace idempotente el
///     consumo — si el broker repite el mensaje, el punto ya existe.
/// </summary>
public class PrecioProyeccion {
    /// <summary>Producto (parte de la clave primaria, espejo de catalog).</summary>
    public long ProductoId { get; set; }

    /// <summary>Instante del punto UTC (parte de la clave primaria).</summary>
    public DateTime Fecha { get; set; }

    /// <summary>Precio en ese instante (decimal).</summary>
    public decimal Precio { get; set; }
}

/// <summary>
///     Base de datos de las proyecciones de Statistics (Fase B · B3-B4).
///     🎓 Primer cambio de arquitectura de statistics en la serie: hasta ahora
///     era el único agregador SIN base de datos (R5) — todo lo preguntaba por
///     Refit. Con la Fase B gana <c>statistics_db</c> (mismo PostgreSQL de
///     siempre) solo para sus COPIAS de lectura: el dominio de nadie vive aquí,
///     la BD la crea el propio servicio con <c>EnsureCreated</c> (patrón del
///     repositorio, sin migraciones versionadas).
/// </summary>
public class ProyeccionDbContext(DbContextOptions<ProyeccionDbContext> options)
    : DbContext(options) {
    /// <summary>Productos de catalog copiados aquí.</summary>
    public DbSet<ProductoProyeccion> Productos => Set<ProductoProyeccion>();

    /// <summary>Categorías de catalog copiadas aquí.</summary>
    public DbSet<CategoriaProyeccion> Categorias => Set<CategoriaProyeccion>();

    /// <summary>Proveedores de catalog copiados aquí.</summary>
    public DbSet<ProveedorProyeccion> Proveedores => Set<ProveedorProyeccion>();

    /// <summary>Usuarios de identity copiados aquí (slice pedidos y usuarios).</summary>
    public DbSet<UsuarioProyeccion> Usuarios => Set<UsuarioProyeccion>();

    /// <summary>Pedidos de orders copiados aquí (slice pedidos y usuarios).</summary>
    public DbSet<PedidoProyeccion> Pedidos => Set<PedidoProyeccion>();

    /// <summary>Líneas de pedido copiadas aquí.</summary>
    public DbSet<PedidoItemProyeccion> PedidoItems => Set<PedidoItemProyeccion>();

    /// <summary>Puntos de serie de precios copiados aquí (slice del histórico).</summary>
    public DbSet<PrecioProyeccion> Precios => Set<PrecioProyeccion>();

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
            e.HasIndex(x => x.CategoriaId);
        });

        modelBuilder.Entity<CategoriaProyeccion>(e => {
            e.ToTable("categorias_proyeccion");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.IsDeleted);
        });

        modelBuilder.Entity<ProveedorProyeccion>(e => {
            e.ToTable("proveedores_proyeccion");
            e.HasKey(x => x.Codigo);
            e.HasIndex(x => x.IsDeleted);
        });

        // ── Slice pedidos y usuarios (Fase B · B4) ────────────────────────

        modelBuilder.Entity<UsuarioProyeccion>(e => {
            e.ToTable("usuarios_proyeccion");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever(); // espejo de identity
            e.HasIndex(x => x.IsDeleted);
        });

        modelBuilder.Entity<PedidoProyeccion>(e => {
            e.ToTable("pedidos_proyeccion");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever(); // espejo del ObjectId
            e.HasIndex(x => x.UserId);                  // filtra por comprador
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

        modelBuilder.Entity<PrecioProyeccion>(e => {
            e.ToTable("precios_proyeccion");
            // Clave compuesta (ProductoId, Fecha): ES la idempotencia del
            // append — un mensaje repetido choca contra la clave y se descarta.
            e.HasKey(x => new { x.ProductoId, x.Fecha });
            e.Property(x => x.ProductoId).ValueGeneratedNever();
            e.Property(x => x.Fecha).ValueGeneratedNever();
        });
    }
}
