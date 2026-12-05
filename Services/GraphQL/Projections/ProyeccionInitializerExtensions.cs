using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.Services.Catalog;
using TiendaApi.Api.Services.Orders;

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

        try {
            int productos = await db.Productos.AnyAsync()
                ? 0
                : await InstantaneaCatalogoAsync(scope);
            int pedidos = await db.Pedidos.AnyAsync()
                ? 0
                : await InstantaneaOrdersAsync(scope);

            logger.LogInformation(
                "✅ Proyección de graphql lista ({Productos} productos y {Pedidos} pedidos importados)",
                productos, pedidos);
        } catch (Exception ex) {
            // No bloquea el arranque: las queries devolverán vacío hasta que
            // el dueño vuelva y se reintente en el próximo reinicio.
            logger.LogError(ex,
                "No se pudo importar la instantánea de los dueños (se reintenta en el próximo arranque)");
        }
    }

    /// <summary>
    ///     Importa productos y categorías (páginas de 100) desde el REST de
    ///     catalog a la proyección local. Devuelve los productos importados.
    /// </summary>
    private static async Task<int> InstantaneaCatalogoAsync(IServiceScope scope) {        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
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

    /// <summary>
    ///     Importa los pedidos de orders desde su ruta interna (B2).
    ///     🎓 <b>Por qué por pull y no porque orders empuje sus eventos</b>: la
    ///     semilla de orders se publica cuando ese servicio arranca, y entonces la
    ///     cola de graphql <b>aún no existe</b> → RabbitMQ descarta los mensajes
    ///     (exchange sin binding). Se midió: 7 pedidos en orders y solo 4 en la
    ///     proyección. La instantánea no depende del orden de arranque.
    /// </summary>
    /// <param name="scope">Alcance DI con los servicios del BFF.</param>
    /// <returns>Pedidos importados.</returns>
    private static async Task<int> InstantaneaOrdersAsync(IServiceScope scope) {
        IOrdersApi ordersApi = scope.ServiceProvider.GetRequiredService<IOrdersApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        List<TiendaApi.Api.Dtos.Pedidos.PedidoDto> pedidos =
            await ordersApi.GetPedidosSnapshotAsync();

        foreach (TiendaApi.Api.Dtos.Pedidos.PedidoDto dto in pedidos) {
            db.Pedidos.Add(new PedidoProyeccion {
                Id = dto.Id,
                UserId = dto.UserId,
                DestinatarioNombre = dto.Destinatario?.NombreCompleto,
                DestinatarioEmail = dto.Destinatario?.Email,
                DestinatarioTelefono = dto.Destinatario?.Telefono,
                DireccionCalle = dto.Destinatario?.Direccion?.Calle,
                DireccionNumero = dto.Destinatario?.Direccion?.Numero,
                DireccionCiudad = dto.Destinatario?.Direccion?.Ciudad,
                DireccionProvincia = dto.Destinatario?.Direccion?.Provincia,
                DireccionPais = dto.Destinatario?.Direccion?.Pais,
                DireccionCodigoPostal = dto.Destinatario?.Direccion?.CodigoPostal,
                Items = (dto.Items ?? [])
                    .Select(i => new PedidoItemProyeccion {
                        ProductoId = i.ProductoId,
                        NombreProducto = i.NombreProducto,
                        Cantidad = i.Cantidad,
                        Precio = i.Precio,
                        Subtotal = i.Subtotal
                    })
                    .ToList(),
                Total = dto.Total,
                Estado = dto.Estado,
                DireccionEnvio = dto.DireccionEnvio,
                IsDeleted = false,
                CreatedAt = dto.CreatedAt,
                // El DTO no expone UpdatedAt: en la instantánea es igual al alta.
                UpdatedAt = dto.CreatedAt
            });
        }

        await db.SaveChangesAsync();
        return pedidos.Count;
    }
}
