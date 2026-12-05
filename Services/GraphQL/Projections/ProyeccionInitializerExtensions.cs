using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.Services.Catalog;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Arranque de la base de datos de proyecciones y su BACKFILL (Fase B · B1).
///     🎓 <b>Por qué hace falta el backfill</b>: una proyección nueva está VACÍA
///     y los tests E2E (y cualquier cliente) esperan que las queries sigan
///     respondiendo igual que el primer día. Al arrancar, si la proyección está
///     vacía, se importa una <b>instantánea</b> del dueño por REST —una sola vez—
///     y a partir de ahí solo llegan eventos. Es el mismo contrato de
///     idempotencia que los <c>Seeder</c> del resto de servicios.
///     🎓 Si catalog no está disponible al arrancar, la instantánea se omite y se
///     reintenta en el próximo arranque (mismo criterio que el resto de siembras:
///     un fallo de proyección no debe tumbar el servicio).
///     🎓 Este servicio es el ÚNICO de los tres agregadores con BD propia: la
///     copia de catálogo aquí, y en fases siguientes la de pedidos (orders) y
///     usuarios (identity) cuando existan sus eventos.
/// </summary>
public static class ProyeccionInitializerExtensions {
    /// <summary>
    ///     Crea <c>graphql_db</c> si no existe y la siembra con una instantánea
    ///     de catalog cuando está vacía.
    /// </summary>
    /// <param name="app">Aplicación construida.</param>
    /// <param name="isDevelopment">En desarrollo se recrea la BD (como el resto).</param>
    public static async Task InitializeProyeccionAsync(this WebApplication app, bool isDevelopment) {
        using IServiceScope scope = app.Services.CreateScope();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();
        ILogger<Program> logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

        logger.LogInformation("Inicializando la base de datos de proyecciones de graphql...");

        if (isDevelopment) {
            // 🎓 Mismo trato que el resto de BDs: en desarrollo se recrea para que
            // las queries no arrastren datos de corridas anteriores.
            await db.Database.EnsureDeletedAsync();
        }

        await db.Database.EnsureCreatedAsync();

        if (await db.Productos.AnyAsync()) {
            logger.LogInformation("Proyección ya poblada: se omite la instantánea");
            return;
        }

        try {
            int productos = await InstantaneaCatalogoAsync(scope);
            logger.LogInformation(
                "✅ Proyección de graphql lista ({Productos} productos proyectados)", productos);
        } catch (Exception ex) {
            // No bloquea el arranque: las queries devolverán vacío hasta que
            // catalog vuelva y se reintente en el próximo reinicio.
            logger.LogError(ex,
                "No se pudo importar la instantánea de catalog (se reintenta en el próximo arranque)");
        }
    }

    /// <summary>
    ///     Importa productos y categorías (páginas de 100) desde el REST de
    ///     catalog a la proyección local. Devuelve los productos importados.
    /// </summary>
    private static async Task<int> InstantaneaCatalogoAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        int total = 0;
        const int pageSize = 100;

        for (int page = 0; ; page++) {
            PagedResult<ProductoDto> pagina =
                await catalogApi.GetProductosAsync(page, pageSize);
            IReadOnlyList<ProductoDto> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (ProductoDto dto in items) {
                db.Productos.Add(new ProductoProyeccion {
                    Id = dto.Id,
                    Nombre = dto.Nombre,
                    Descripcion = dto.Descripcion,
                    Precio = dto.Precio,
                    Stock = dto.Stock,
                    Imagen = dto.Imagen,
                    CategoriaId = dto.Categoria.Id,
                    CategoriaNombre = dto.Categoria.Nombre,
                    ProveedorCodigo = dto.Proveedor?.Codigo,
                    ProveedorNombre = dto.Proveedor?.Nombre,
                    IsDeleted = false,
                    CreatedAt = dto.CreatedAt,
                    UpdatedAt = dto.UpdatedAt
                });
                total++;
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        for (int page = 0; ; page++) {
            PagedResult<TiendaApi.Api.Dtos.Categorias.CategoriaDto> pagina =
                await catalogApi.GetCategoriasAsync(page, pageSize);
            IReadOnlyList<TiendaApi.Api.Dtos.Categorias.CategoriaDto> items =
                pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (TiendaApi.Api.Dtos.Categorias.CategoriaDto dto in items) {
                db.Categorias.Add(new CategoriaProyeccion {
                    Id = dto.Id,
                    Nombre = dto.Nombre,
                    Descripcion = dto.Descripcion,
                    IsDeleted = false,
                    CreatedAt = dto.CreatedAt,
                    UpdatedAt = dto.UpdatedAt
                });
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        await db.SaveChangesAsync();
        return total;
    }
}
