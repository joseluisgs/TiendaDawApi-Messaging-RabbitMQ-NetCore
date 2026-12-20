using Microsoft.EntityFrameworkCore;

namespace TiendaApi.Api.Data;

/// <summary>
///     Fila de la PROYECCIÓN de productos en <c>backup_db</c> (Fase B · B4).
///     🎓 Backup pasa de pedir el catálogo por Refit en cada export a leer su
///     propia copia, mantenida viva con los eventos
///     <c>Proyectar{Producto,Categoria,Proveedor}</c> que publica catalog.
///     🎓 A diferencia de la copia de statistics (lean, solo los campos que
///     cruza su calculadora), la copia de backup es COMPLETA: el backup debe
///     exportar exactamente lo que hay en el dueño —descripción, imagen,
///     contacto, fechas y <c>IsDeleted</c>— para que el round-trip lo
///     restituya tal cual. El espejo de cada servicio refleja LO QUE LEE.
///     La clave es el MISMO Id que en catalog (no genera identidad: llega en
///     el evento).
/// </summary>
public class ProductoProyeccion {
    /// <summary>Id espejo de catalog (no es identidad: llega en el evento).</summary>
    public long Id { get; set; }

    /// <summary>Nombre comercial.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Descripción larga (el backup la exporta).</summary>
    public string Descripcion { get; set; } = string.Empty;

    /// <summary>Precio (dinero = decimal de punta a punta).</summary>
    public decimal Precio { get; set; }

    /// <summary>Unidades en stock.</summary>
    public int Stock { get; set; }

    /// <summary>URL de la imagen (o la del fichero por defecto).</summary>
    public string? Imagen { get; set; }

    /// <summary>Id de la categoría (el backup exporta la FK en plano).</summary>
    public long CategoriaId { get; set; }

    /// <summary>Código del proveedor (FK en plano); null si no tiene.</summary>
    public string? ProveedorCodigo { get; set; }

    /// <summary>Borrado lógico: el export con incluirBorrados lo respeta.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de categorías en <c>backup_db</c>.</summary>
public class CategoriaProyeccion {
    /// <summary>Id espejo de catalog (no es identidad).</summary>
    public long Id { get; set; }

    /// <summary>Nombre visible.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Descripción (el backup la exporta).</summary>
    public string? Descripcion { get; set; }

    /// <summary>Borrado lógico: el export con incluirBorrados lo respeta.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Fila de la PROYECCIÓN de proveedores en <c>backup_db</c>.</summary>
public class ProveedorProyeccion {
    /// <summary>Clave natural del proveedor.</summary>
    public string Codigo { get; set; } = string.Empty;

    /// <summary>Nombre comercial.</summary>
    public string Nombre { get; set; } = string.Empty;

    /// <summary>Descripción (el backup la exporta).</summary>
    public string? Descripcion { get; set; }

    /// <summary>Contacto (el backup lo exporta).</summary>
    public string? Contacto { get; set; }

    /// <summary>Borrado lógico: el export con incluirBorrados lo respeta.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Alta del registro en catalog (UTC).</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Última modificación en catalog (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
///     Base de datos de las proyecciones de Backup (Fase B · B4).
///     🎓 Backup era, con statistics, uno de los agregadores SIN base de datos
///     (R5): el <b>export</b> leía por Refit las rutas públicas de catalog en
///     CADA descarga. Con la Fase B gana <c>backup_db</c> (mismo PostgreSQL de
///     siempre) solo para su COPIA de lectura: el <b>import</b> sigue escribiendo
///     en los endpoints internos de catalog —el dueño valida y hace el upsert—,
///     así que el dominio de nadie vive aquí. La BD la crea el propio servicio
///     con <c>EnsureCreated</c> (patrón del repositorio, sin migraciones).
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
