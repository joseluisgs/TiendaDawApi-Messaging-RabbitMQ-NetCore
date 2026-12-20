using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Categorias;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.Dtos.Proveedores;
using TiendaApi.Api.Services.Catalog;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Arranque de la base de datos de proyecciones y su BACKFILL (Fase B · B4).
///     🎓 <b>Por qué hace falta el backfill</b>: una proyección nueva está VACÍA
///     y el export tendría que devolver los mismos datos que el primer día. Al
///     arrancar, si la copia está vacía, se importa una <b>instantánea</b> de
///     catalog por REST —una sola vez— y a partir de ahí solo llegan eventos.
///     Es el mismo contrato de idempotencia que los <c>Seeder</c> del resto de
///     servicios (y la misma lección de B1/B2/B3).
///     🎓 <b>Por qué por pull y no porque catalog empuje</b>: catalog siembra sus
///     datos al arrancar (5º) y la cola de backup aún no existe entonces —
///     RabbitMQ descarta los mensajes (exchange sin binding, medido en B2).
///     La instantánea no depende del orden de arranque.
///     🎓 <b>Incluidos los borrados</b>: el export con
///     <c>incluirBorrados=true</c> los incluía antes pidiéndolos aparte al
///     listado público; ahora se importan aquí (los DTOs públicos no traen la
///     bandera, así que el filtro <c>?isDeleted=true</c> de la consulta ES la
///     marca de la fila).
///     🎓 Si catalog no está disponible al arrancar, la instantánea se omite y
///     se reintenta en el próximo arranque (un fallo de proyección no debe
///     tumbar el servicio).
/// </summary>
public static class ProyeccionInitializerExtensions {
    /// <summary>
    ///     Crea <c>backup_db</c> si no existe y la siembra con una instantánea
    ///     de catalog cuando está vacía.
    /// </summary>
    /// <param name="app">Aplicación construida.</param>
    /// <param name="isDevelopment">En desarrollo se recrea la BD (como el resto).</param>
    public static async Task InitializeProyeccionAsync(this WebApplication app, bool isDevelopment) {
        using IServiceScope scope = app.Services.CreateScope();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();
        ILogger<Program> logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

        logger.LogInformation("Inicializando la base de datos de proyecciones de backup...");

        if (isDevelopment) {
            // 🎓 Mismo trato que el resto de BDs: en desarrollo se recrea para
            // que el export no arrastre datos de corridas anteriores.
            await db.Database.EnsureDeletedAsync();
        }

        await db.Database.EnsureCreatedAsync();

        try {
            // Comprobación por tabla (como en graphql y statistics): si una
            // parte ya está poblada se salta y solo se rellena la que falta —
            // el arranque es reanudable aunque el importe anterior se cortara
            // a medias.
            int productos = await db.Productos.AnyAsync()
                ? 0
                : await InstantaneaProductosAsync(scope);
            int categorias = await db.Categorias.AnyAsync()
                ? 0
                : await InstantaneaCategoriasAsync(scope);
            int proveedores = await db.Proveedores.AnyAsync()
                ? 0
                : await InstantaneaProveedoresAsync(scope);

            logger.LogInformation(
                "✅ Proyección de backup lista ({Productos} productos, {Categorias} categorías y {Proveedores} proveedores importados)",
                productos, categorias, proveedores);
        } catch (Exception ex) {
            // No bloquea el arranque: el export devolverá vacío hasta que el
            // dueño vuelva y se reintente en el próximo reinicio.
            logger.LogError(ex,
                "No se pudo importar la instantánea de catalog (se reintenta en el próximo arranque)");
        }
    }

    /// <summary>
    ///     Importa TODOS los productos (páginas de 100): primero los visibles y
    ///     después los borrados, que el listado público no devuelve.
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Productos importados.</returns>
    private static async Task<int> InstantaneaProductosAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        int total = 0;
        const int pageSize = 100;

        // 🎓 Guarda contra solapamiento: si un producto se borra justo entre
        // las dos pasadas aparecería en las dos consultas → choque de clave
        // primaria (mismo criterio que en B3).
        var importados = new HashSet<long>();

        for (int page = 0; ; page++) {
            PagedResult<ProductoDto> pagina = await catalogApi.GetProductosAsync(page, pageSize);
            IReadOnlyList<ProductoDto> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (ProductoDto dto in items) {
                if (importados.Add(dto.Id)) {
                    db.Productos.Add(new ProductoProyeccion {
                        Id = dto.Id,
                        Nombre = dto.Nombre,
                        Descripcion = dto.Descripcion,
                        Precio = dto.Precio,
                        Stock = dto.Stock,
                        Imagen = dto.Imagen,
                        CategoriaId = dto.Categoria.Id,
                        ProveedorCodigo = dto.Proveedor?.Codigo,
                        IsDeleted = false,
                        CreatedAt = dto.CreatedAt,
                        UpdatedAt = dto.UpdatedAt
                    });
                    total++;
                }
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        // Los borrados: mismo recorrido con el filtro isDeleted=true (la API
        // devuelve SOLO los borrados; para el export son imprescindibles).
        for (int page = 0; ; page++) {
            PagedResult<ProductoDto> pagina =
                await catalogApi.GetProductosBorradosAsync(page, pageSize, true);
            IReadOnlyList<ProductoDto> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (ProductoDto dto in items) {
                if (importados.Add(dto.Id)) {
                    db.Productos.Add(new ProductoProyeccion {
                        Id = dto.Id,
                        Nombre = dto.Nombre,
                        Descripcion = dto.Descripcion,
                        Precio = dto.Precio,
                        Stock = dto.Stock,
                        Imagen = dto.Imagen,
                        CategoriaId = dto.Categoria.Id,
                        ProveedorCodigo = dto.Proveedor?.Codigo,
                        IsDeleted = true,
                        CreatedAt = dto.CreatedAt,
                        UpdatedAt = dto.UpdatedAt
                    });
                    total++;
                }
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        await db.SaveChangesAsync();
        return total;
    }

    /// <summary>
    ///     Importa TODAS las categorías (páginas de 100): visibles y borradas.
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Categorías importadas.</returns>
    private static async Task<int> InstantaneaCategoriasAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        int total = 0;
        const int pageSize = 100;
        var importados = new HashSet<long>();

        for (int page = 0; ; page++) {
            PagedResult<CategoriaDto> pagina =
                await catalogApi.GetCategoriasAsync(page, pageSize);
            IReadOnlyList<CategoriaDto> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (CategoriaDto dto in items) {
                if (importados.Add(dto.Id)) {
                    db.Categorias.Add(new CategoriaProyeccion {
                        Id = dto.Id,
                        Nombre = dto.Nombre,
                        Descripcion = dto.Descripcion,
                        IsDeleted = false,
                        CreatedAt = dto.CreatedAt,
                        UpdatedAt = dto.UpdatedAt
                    });
                    total++;
                }
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        for (int page = 0; ; page++) {
            PagedResult<CategoriaDto> pagina =
                await catalogApi.GetCategoriasBorradasAsync(page, pageSize, true);
            IReadOnlyList<CategoriaDto> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (CategoriaDto dto in items) {
                if (importados.Add(dto.Id)) {
                    db.Categorias.Add(new CategoriaProyeccion {
                        Id = dto.Id,
                        Nombre = dto.Nombre,
                        Descripcion = dto.Descripcion,
                        IsDeleted = true,
                        CreatedAt = dto.CreatedAt,
                        UpdatedAt = dto.UpdatedAt
                    });
                    total++;
                }
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        await db.SaveChangesAsync();
        return total;
    }

    /// <summary>
    ///     Importa los proveedores desde la ruta INTERNA de catalog: visibles
    ///     y borrados (el listado público exige ADMIN — ver el hallazgo de B3).
    ///     🎓 Aquí no hay paginación: la ruta interna devuelve el listado
    ///     completo en una sola llamada (como en statistics).
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Proveedores importados.</returns>
    private static async Task<int> InstantaneaProveedoresAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        // Guarda anti-choque: si un proveedor se borra entre las dos consultas
        // aparecería en las dos → choque de clave primaria.
        var importados = new HashSet<string>(StringComparer.Ordinal);
        int total = 0;

        List<ProveedorDto> activos = await catalogApi.GetProveedoresSnapshotAsync();
        foreach (ProveedorDto dto in activos) {
            if (importados.Add(dto.Codigo)) {
                db.Proveedores.Add(new ProveedorProyeccion {
                    Codigo = dto.Codigo,
                    Nombre = dto.Nombre,
                    Descripcion = dto.Descripcion,
                    Contacto = dto.Contacto,
                    IsDeleted = false,
                    CreatedAt = dto.CreatedAt,
                    UpdatedAt = dto.UpdatedAt
                });
                total++;
            }
        }

        List<ProveedorDto> borrados = await catalogApi.GetProveedoresBorradosSnapshotAsync();
        foreach (ProveedorDto dto in borrados) {
            if (importados.Add(dto.Codigo)) {
                db.Proveedores.Add(new ProveedorProyeccion {
                    Codigo = dto.Codigo,
                    Nombre = dto.Nombre,
                    Descripcion = dto.Descripcion,
                    Contacto = dto.Contacto,
                    IsDeleted = true,
                    CreatedAt = dto.CreatedAt,
                    UpdatedAt = dto.UpdatedAt
                });
                total++;
            }
        }

        await db.SaveChangesAsync();
        return total;
    }
}
