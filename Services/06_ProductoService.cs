using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;
using SIGIPP.Models;

namespace SIGIPP.Services
{
    public interface IProductoService
    {
        Task<List<Producto>> ObtenerTodosAsync();
        Task<Producto?> ObtenerPorIdAsync(int id);
        Task<List<Categoria>> ObtenerCategoriasAsync();
        Task<(bool Success, string Message, Producto? Producto)> CrearAsync(Producto producto);
        Task<(bool Success, string Message)> ActualizarAsync(int id, Producto producto);
    }

    public class ProductoService : IProductoService
    {
        private readonly SIGIPPContext _context;

        public ProductoService(SIGIPPContext context)
        {
            _context = context;
        }

        public async Task<List<Producto>> ObtenerTodosAsync()
        {
            return await _context.Productos
                .AsNoTracking()
                .Include(p => p.Categoria)
                .OrderBy(p => p.Nombre)
                .ToListAsync();
        }

        public async Task<Producto?> ObtenerPorIdAsync(int id)
        {
            return await _context.Productos
                .Include(p => p.Categoria)
                .FirstOrDefaultAsync(p => p.IdProducto == id);
        }

        public async Task<List<Categoria>> ObtenerCategoriasAsync()
        {
            return await _context.Categorias
                .Where(c => c.Estado == 1)
                .OrderBy(c => c.Nombre)
                .ToListAsync();
        }

        public async Task<(bool Success, string Message, Producto? Producto)> CrearAsync(
            Producto producto)
        {
            if (string.IsNullOrWhiteSpace(producto.SKU))
                return (false, "El código SKU es obligatorio.", null);

            if (string.IsNullOrWhiteSpace(producto.Nombre))
                return (false, "El nombre del producto es obligatorio.", null);

            if (producto.Precio <= 0)
                return (false, "El precio debe ser mayor a cero.", null);

            if (producto.MargenPorcentaje is < 0 or > 100)
                return (false, "El margen debe estar entre 0% y 100%.", null);

            if (producto.StockActual < 0)
                return (false, "El stock actual no puede ser negativo.", null);

            if (producto.StockMinimo < 0)
                return (false, "El stock mínimo no puede ser negativo.", null);

            bool skuExiste = await _context.Productos
                .AnyAsync(p => p.SKU == producto.SKU);

            if (skuExiste)
                return (false, "Ya existe un producto con ese código SKU.", null);

            bool nombreExiste = await _context.Productos
                .AnyAsync(p => p.Nombre.ToLower() == producto.Nombre.ToLower());

            if (nombreExiste)
                return (false, "Ya existe un producto con ese nombre.", null);

            bool categoriaExiste = await _context.Categorias
                .AnyAsync(c => c.IdCategoria == producto.IdCategoria &&
                               c.Estado == 1);

            if (!categoriaExiste)
                return (false, "La categoría seleccionada no es válida.", null);

            producto.SKU = producto.SKU.Trim();
            producto.Nombre = producto.Nombre.Trim();
            producto.StockActual = 0;

            _context.Productos.Add(producto);
            await _context.SaveChangesAsync();

            return (true, "Producto registrado correctamente.", producto);
        }

        public async Task<(bool Success, string Message)> ActualizarAsync(
            int id,
            Producto producto)
        {
            var productoDb = await _context.Productos
                .FirstOrDefaultAsync(p => p.IdProducto == id);

            if (productoDb == null)
                return (false, "El producto no existe.");

            if (string.IsNullOrWhiteSpace(producto.SKU))
                return (false, "El código SKU es obligatorio.");

            if (string.IsNullOrWhiteSpace(producto.Nombre))
                return (false, "El nombre del producto es obligatorio.");

            if (producto.Precio <= 0)
                return (false, "El precio debe ser mayor a cero.");

            if (producto.MargenPorcentaje is < 0 or > 100)
                return (false, "El margen debe estar entre 0% y 100%.");

            if (producto.StockActual < 0)
                return (false, "El stock actual no puede ser negativo.");

            if (producto.StockMinimo < 0)
                return (false, "El stock mínimo no puede ser negativo.");

            bool skuExiste = await _context.Productos
                .AnyAsync(p =>
                    p.SKU == producto.SKU &&
                    p.IdProducto != id);

            if (skuExiste)
                return (false, "Ya existe otro producto con ese código SKU.");

            bool nombreExiste = await _context.Productos
                .AnyAsync(p =>
                    p.Nombre.ToLower() == producto.Nombre.ToLower() &&
                    p.IdProducto != id);

            if (nombreExiste)
                return (false, "Ya existe otro producto con ese nombre.");

            bool categoriaExiste = await _context.Categorias
                .AnyAsync(c =>
                    c.IdCategoria == producto.IdCategoria &&
                    c.Estado == 1);

            if (!categoriaExiste)
                return (false, "La categoría seleccionada no es válida.");

            productoDb.SKU = producto.SKU.Trim();
            productoDb.Nombre = producto.Nombre.Trim();
            productoDb.IdCategoria = producto.IdCategoria;
            productoDb.Precio = producto.Precio;
            productoDb.MargenPorcentaje = producto.MargenPorcentaje;
            productoDb.StockMinimo = producto.StockMinimo;
            productoDb.Estado = producto.Estado;

            await _context.SaveChangesAsync();

            return (true, "Producto actualizado correctamente.");
        }
    }
}