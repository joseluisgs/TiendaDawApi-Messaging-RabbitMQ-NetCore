using BuildingBlocks.Messaging.Contracts;
using TiendaApi.Api.Dtos.Productos;
using TiendaApi.Api.Models;

namespace TiendaApi.Api.Projections;

/// <summary>
///     Fábricas de los contratos de proyección (Fase B) que publica catalog.
///     🎓 <b>Un único punto de construcción</b> en vez de montar los registros
///     en cada command: así los 11 puntos de publicación (5 de producto, 3 de
///     categoría y 3 de proveedor) escriben UNA línea y todas las proyecciones
///     reciben exactamente los mismos campos.
///     🎓 El borrado es lógico (<c>IsDeleted</c>), de modo que alta,
///     modificación y borrado publican el MISMO contrato con distinto flag y el
///     consumidor hace un simple <c>upsert</c>.
///     🎓 La navegación (<c>Categoria</c>, <c>Proveedor</c>) viaja
///     desnormalizada en el mensaje: el consumidor nunca vuelve a preguntarle a
///     catalog (event-carried state transfer).
/// </summary>
public static class CatalogoProyeccion {
    /// <summary>Producto a partir del DTO ya montado por el command.</summary>
    public static ProyectarProducto De(ProductoDto dto, bool isDeleted = false) =>
        new(
            dto.Id,
            dto.Nombre,
            dto.Descripcion,
            dto.Precio,
            dto.Stock,
            dto.Imagen,
            dto.Categoria.Id,
            dto.Categoria.Nombre,
            dto.Proveedor?.Codigo,
            dto.Proveedor?.Nombre,
            isDeleted,
            dto.CreatedAt,
            dto.UpdatedAt);

    /// <summary>Producto a partir de la entidad cargada (borrados lógicos).</summary>
    public static ProyectarProducto De(Producto producto, bool isDeleted = false) =>
        new(
            producto.Id,
            producto.Nombre,
            producto.Descripcion,
            producto.Precio,
            producto.Stock,
            producto.Imagen,
            producto.CategoriaId,
            producto.Categoria?.Nombre,
            producto.Proveedor?.Codigo,
            producto.Proveedor?.Nombre,
            isDeleted,
            producto.CreatedAt,
            producto.UpdatedAt);

    /// <summary>Categoría (alta, modificación o borrado lógico).</summary>
    public static ProyectarCategoria De(Categoria categoria, bool isDeleted = false) =>
        new(
            categoria.Id,
            categoria.Nombre,
            categoria.Descripcion,
            isDeleted,
            categoria.CreatedAt,
            categoria.UpdatedAt);

    /// <summary>Proveedor (alta, modificación o borrado lógico).</summary>
    public static ProyectarProveedor De(Proveedor proveedor, bool isDeleted = false) =>
        new(
            proveedor.Codigo,
            proveedor.Nombre,
            proveedor.Descripcion,
            proveedor.Contacto,
            isDeleted,
            proveedor.CreatedAt,
            proveedor.UpdatedAt);
}
