using Microsoft.EntityFrameworkCore;
using TiendaApi.Api.Data;
using TiendaApi.Api.Dtos.Common;
using TiendaApi.Api.Dtos.Historial;
using TiendaApi.Api.Services.Catalog;
using TiendaApi.Api.Services.Historial;
using TiendaApi.Api.Services.Identity;
using TiendaApi.Api.Services.Orders;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Arranque de la base de datos de proyecciones y su BACKFILL (Fase B · B3-B4).
///     🎓 <b>Por qué hace falta el backfill</b>: una proyección nueva está VACÍA
///     y las vistas de estadísticas (y los tests E2E) esperan los mismos números
///     que el primer día. Al arrancar, si la proyección está vacía, se importa
///     una <b>instantánea</b> de los dueños por REST —una sola vez— y a partir
///     de ahí solo llegan eventos. Es el mismo contrato de idempotencia que los
///     <c>Seeder</c> del resto de servicios.
///     🎓 <b>Por qué por pull y no porque empujen</b>: catalog siembra sus
///     datos al arrancar (5º) y la cola de statistics aún no existe entonces —
///     RabbitMQ descarta los mensajes (exchange sin binding, medido en B2 con
///     los pedidos). La instantánea no depende del orden de arranque.
///     🎓 Si un dueño no está disponible al arrancar, esa instantánea se omite
///     y se reintenta en el próximo arranque (un fallo de proyección no debe
///     tumbar el servicio).
/// </summary>
public static class ProyeccionInitializerExtensions {
    /// <summary>
    ///     Crea <c>statistics_db</c> si no existe y la siembra con una
    ///     instantánea de los dueños cuando está vacía.
    /// </summary>
    /// <param name="app">Aplicación construida.</param>
    /// <param name="isDevelopment">En desarrollo se recrea la BD (como el resto).</param>
    public static async Task InitializeProyeccionAsync(this WebApplication app, bool isDevelopment) {
        using IServiceScope scope = app.Services.CreateScope();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();
        ILogger<Program> logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

        logger.LogInformation("Inicializando la base de datos de proyecciones de statistics...");

        if (isDevelopment) {
            // 🎓 Mismo trato que el resto de BDs: en desarrollo se recrea para que
            // las vistas no arrastren datos de corridas anteriores.
            await db.Database.EnsureDeletedAsync();
        }

        await db.Database.EnsureCreatedAsync();

        try {
            // Comprobación por tabla (como en graphql): si una parte ya está
            // poblada se salta y solo se rellena la que falta — el arranque es
            // reanudable aunque el importe anterior se cortara a medias.
            int productos = await db.Productos.AnyAsync()
                ? 0
                : await InstantaneaProductosAsync(scope);
            int categorias = await db.Categorias.AnyAsync()
                ? 0
                : await InstantaneaCategoriasAsync(scope);
            int proveedores = await db.Proveedores.AnyAsync()
                ? 0
                : await InstantaneaProveedoresAsync(scope);
            int pedidos = await db.Pedidos.AnyAsync()
                ? 0
                : await InstantaneaPedidosAsync(scope);
            int usuarios = await db.Usuarios.AnyAsync()
                ? 0
                : await InstantaneaUsuariosAsync(scope);
            int precios = await ImportarPreciosAsync(scope);

            logger.LogInformation(
                "✅ Proyección de statistics lista ({Productos} productos, {Categorias} categorías, {Proveedores} proveedores, {Pedidos} pedidos, {Usuarios} usuarios y {Precios} puntos de precio importados)",
                productos, categorias, proveedores, pedidos, usuarios, precios);
        } catch (Exception ex) {
            // No bloquea el arranque: las vistas devolverán vacío hasta que
            // el dueño vuelva y se reintente en el próximo reinicio.
            logger.LogError(ex,
                "No se pudo importar la instantánea (se reintenta en el próximo arranque)");
        }
    }

    /// <summary>
    ///     Importa TODOS los productos (páginas de 100): primero los visibles y
    ///     después los borrados, que el listado público no devuelve.
    ///     🎓 Los borrados hacen falta para el contador de <c>ResumenProductos</c>
    ///     (total = activos + borrados): antes se pedía aparte por Refit, ahora
    ///     conviven en la copia marcados con <c>IsDeleted</c>.
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Productos importados.</returns>
    private static async Task<int> InstantaneaProductosAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        int total = 0;
        const int pageSize = 100;

        // 🎓 Guarda contra solapamiento: si un producto se borra justo entre las
        // dos pasadas aparecería en las dos consultas → choque de clave primaria.
        var importados = new HashSet<long>();

        for (int page = 0; ; page++) {
            PagedResult<ProductoSnapshot> pagina =
                await catalogApi.GetProductosAsync(page, pageSize);
            IReadOnlyList<ProductoSnapshot> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (ProductoSnapshot dto in items) {
                if (importados.Add(dto.Id)) {
                    db.Productos.Add(new ProductoProyeccion {
                        Id = dto.Id,
                        Nombre = dto.Nombre,
                        Precio = dto.Precio,
                        Stock = dto.Stock,
                        CategoriaId = dto.Categoria?.Id ?? 0,
                        ProveedorCodigo = dto.Proveedor?.Codigo,
                        IsDeleted = false,
                        CreatedAt = dto.CreatedAt,
                        UpdatedAt = dto.CreatedAt
                    });
                    total++;
                }
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        // Los borrados: mismo recorrido con el filtro isDeleted=true (la API
        // devuelve SOLO los borrados, que es justo el contador que antes se
        // usaba de TotalCount).
        for (int page = 0; ; page++) {
            PagedResult<ProductoSnapshot> pagina =
                await catalogApi.GetProductosBorradosAsync(page, pageSize, true);
            IReadOnlyList<ProductoSnapshot> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (ProductoSnapshot dto in items) {
                if (importados.Add(dto.Id)) {
                    db.Productos.Add(new ProductoProyeccion {
                        Id = dto.Id,
                        Nombre = dto.Nombre,
                        Precio = dto.Precio,
                        Stock = dto.Stock,
                        CategoriaId = dto.Categoria?.Id ?? 0,
                        ProveedorCodigo = dto.Proveedor?.Codigo,
                        IsDeleted = true,
                        CreatedAt = dto.CreatedAt,
                        UpdatedAt = dto.CreatedAt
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
    ///     Importa las categorías visibles (páginas de 100) desde el REST de
    ///     catalog a la proyección local.
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Categorías importadas.</returns>
    private static async Task<int> InstantaneaCategoriasAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        int total = 0;
        const int pageSize = 100;

        for (int page = 0; ; page++) {
            PagedResult<CategoriaSnapshot> pagina =
                await catalogApi.GetCategoriasAsync(page, pageSize);
            IReadOnlyList<CategoriaSnapshot> items = pagina.Items?.ToList() ?? [];
            if (items.Count == 0) {
                break;
            }

            foreach (CategoriaSnapshot dto in items) {
                db.Categorias.Add(new CategoriaProyeccion {
                    Id = dto.Id,
                    Nombre = dto.Nombre,
                    IsDeleted = false,
                    CreatedAt = default,
                    UpdatedAt = default
                });
                total++;
            }

            if (items.Count < pageSize) {
                break;
            }
        }

        await db.SaveChangesAsync();
        return total;
    }

    /// <summary>
    ///     Importa los proveedores visibles desde la ruta INTERNA de catalog.
    ///     🎓 <b>Por qué interna y no el listado público</b>: ese endpoint exige
    ///     ADMIN y aquí no hay petición entrante de la que reenviar el JWT —
    ///     medido en B3: se recibía 401 y la copia de statistics quedaba sin
    ///     los proveedores de la semilla (mismo criterio que la ruta interna de
    ///     pedidos de orders en B2).
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Proveedores importados.</returns>
    private static async Task<int> InstantaneaProveedoresAsync(IServiceScope scope) {
        ICatalogApi catalogApi = scope.ServiceProvider.GetRequiredService<ICatalogApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        // Una sola llamada: la ruta interna devuelve el listado completo (el
        // filtro global del repositorio excluye los borrados).
        List<ProveedorSnapshot> proveedores = await catalogApi.GetProveedoresSnapshotAsync();

        foreach (ProveedorSnapshot dto in proveedores) {
            db.Proveedores.Add(new ProveedorProyeccion {
                Codigo = dto.Codigo,
                Nombre = dto.Nombre,
                IsDeleted = false,
                CreatedAt = default,
                UpdatedAt = default
            });
        }

        await db.SaveChangesAsync();
        return proveedores.Count;
    }

    /// <summary>
    ///     Importa TODOS los pedidos visibles desde la ruta INTERNA de orders
    ///     (B4 · slice pedidos y usuarios).
    ///     🎓 Una sola llamada: la ruta interna devuelve el listado completo
    ///     (la pública exige JWT y en el arranque no hay petición de la que
    ///     reenviarlo — hallazgo de B3 aplicado aquí sin repetirlo).
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Pedidos importados.</returns>
    private static async Task<int> InstantaneaPedidosAsync(IServiceScope scope) {
        IOrdersApi ordersApi = scope.ServiceProvider.GetRequiredService<IOrdersApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        List<PedidoSnapshot> pedidos = await ordersApi.GetPedidosSnapshotAsync();

        foreach (PedidoSnapshot dto in pedidos) {
            var fila = new PedidoProyeccion {
                Id = dto.Id,
                UserId = dto.UserId,
                Total = dto.Total,
                Estado = dto.Estado,
                IsDeleted = dto.IsDeleted,
                CreatedAt = dto.CreatedAt,
                // El DTO interno no trae UpdatedAt (mismo dato que en B2):
                // se usa el alta, como hacía el mapeo viejo del servicio.
                UpdatedAt = dto.CreatedAt
            };

            foreach (PedidoItemSnapshot linea in dto.Items ?? []) {
                fila.Items.Add(new PedidoItemProyeccion {
                    PedidoId = dto.Id,
                    ProductoId = linea.ProductoId,
                    NombreProducto = linea.NombreProducto,
                    Cantidad = linea.Cantidad,
                    Precio = linea.Precio,
                    Subtotal = linea.Precio * linea.Cantidad
                });
            }

            db.Pedidos.Add(fila);
        }

        await db.SaveChangesAsync();
        return pedidos.Count;
    }

    /// <summary>
    ///     Importa TODOS los usuarios visibles desde la ruta INTERNA de
    ///     identity (B4 · slice pedidos y usuarios).
    ///     🎓 La semilla de identity arranca en el 1º puesto — muy antes de que
    ///     exista la cola de statistics — así que sus eventos se pierden y el
    ///     backfill es obligatorio (misma lección que B1/B2/B3).
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Usuarios importados.</returns>
    private static async Task<int> InstantaneaUsuariosAsync(IServiceScope scope) {
        IUsersApi usersApi = scope.ServiceProvider.GetRequiredService<IUsersApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        List<UsuarioSnapshot> usuarios = await usersApi.GetUsuariosSnapshotAsync();

        foreach (UsuarioSnapshot dto in usuarios) {
            db.Usuarios.Add(new UsuarioProyeccion {
                Id = dto.Id,
                UserName = dto.UserName,
                Email = null, // el DTO interno no lo trae; el evento sí
                IsDeleted = false,
                CreatedAt = dto.CreatedAt,
                UpdatedAt = dto.CreatedAt
            });
        }

        await db.SaveChangesAsync();
        return usuarios.Count;
    }

    /// <summary>
    ///     Importa las series de precios de TODOS los productos desde la ruta
    ///     INTERNA de historical (slice del histórico).
    ///     🎓 <b>Reanudable POR PRODUCTO</b>: si un producto ya tiene puntos en la
    ///     copia, se salta — un corte a mitad no pierde lo importado ni lo repite.
    ///     🎓 <b>Ventanas de 200</b>: la fuente limita cada consulta a 200 puntos
    ///     (el mismo techo que usa la vista) y devuelve la serie de más reciente a
    ///     más antiguo; se pide moviendo <c>hasta</c> hacia atrás hasta agotarla —
    ///     copia EXACTA sin tocar el contrato del dueño.
    /// </summary>
    /// <param name="scope">Alcance DI del servicio.</param>
    /// <returns>Puntos de precio importados.</returns>
    private static async Task<int> ImportarPreciosAsync(IServiceScope scope) {
        IHistorialApi historialApi = scope.ServiceProvider.GetRequiredService<IHistorialApi>();
        ProyeccionDbContext db = scope.ServiceProvider.GetRequiredService<ProyeccionDbContext>();

        int total = 0;
        List<long> productos = await db.Productos.Select(p => p.Id).ToListAsync();

        foreach (long productoId in productos) {
            // Reanudabilidad por producto (los precios NO son una tabla con
            // AnyAsync global: cada producto se importa solo si está vacío).
            if (await db.Precios.AnyAsync(p => p.ProductoId == productoId)) {
                continue;
            }

            DateTime? hasta = null;
            while (true) {
                List<HistorialPrecioDto>? ventana =
                    await historialApi.GetHistorialPreciosAsync(productoId, null, hasta, 200);
                if (ventana is null || ventana.Count == 0) {
                    break;
                }

                foreach (HistorialPrecioDto punto in ventana) {
                    db.Precios.Add(new PrecioProyeccion {
                        ProductoId = productoId,
                        Fecha = punto.Fecha,
                        Precio = punto.Precio
                    });
                    total++;
                }

                await db.SaveChangesAsync();

                if (ventana.Count < 200) {
                    break;
                }

                // Siguiente ventana: un tick por debajo del punto más antiguo
                // (la serie viene en orden descendente, sin solapamiento).
                hasta = ventana.Min(p => p.Fecha).AddTicks(-1);
            }
        }

        return total;
    }
}
