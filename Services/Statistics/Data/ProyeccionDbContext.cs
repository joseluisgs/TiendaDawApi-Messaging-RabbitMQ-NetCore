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
///     Base de datos de las proyecciones de Statistics (Fase B · B3).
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
    }
}
