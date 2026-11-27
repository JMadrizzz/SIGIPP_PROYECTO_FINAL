using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIGIPP.Data;
using SIGIPP.Models;
using SIGIPP.Services;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace SIGIPP.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class ProductosController : ControllerBase
    {
        private readonly IProductoService _productoService;
        private readonly SIGIPPContext _context;
        private readonly IAuthorizationService _authorizationService;

        public ProductosController(
            IProductoService productoService,
            SIGIPPContext context,
            IAuthorizationService authorizationService)
        {
            _productoService = productoService;
            _context = context;
            _authorizationService = authorizationService;
        }

        [HttpGet]
        [Authorize(Policy = "InventarioLectura")]
        public async Task<IActionResult> ObtenerTodos(
            [FromQuery] int? pagina,
            [FromQuery] int tamanoPagina = 50,
            [FromQuery] string? busqueda = null,
            [FromQuery] int? idCategoria = null,
            [FromQuery] string? disponibilidad = null)
        {
            if (pagina.HasValue)
            {
                if (idCategoria is <= 0)
                    return BadRequest(new { message = "La categoría seleccionada no es válida." });

                if (!string.IsNullOrWhiteSpace(disponibilidad) &&
                    disponibilidad is not ("disponible" or "agotado" or "bajo"))
                    return BadRequest(new { message = "El filtro de disponibilidad no es válido." });

                pagina = Math.Max(1, pagina.Value);
                tamanoPagina = Math.Clamp(tamanoPagina, 1, 100);
                var consulta = _context.Productos.AsNoTracking().AsQueryable();

                if (!string.IsNullOrWhiteSpace(busqueda))
                {
                    var termino = busqueda.Trim();
                    consulta = consulta.Where(producto =>
                        producto.Nombre.Contains(termino) ||
                        producto.SKU.Contains(termino));
                }
                if (idCategoria.HasValue)
                    consulta = consulta.Where(producto => producto.IdCategoria == idCategoria.Value);

                consulta = disponibilidad switch
                {
                    "disponible" => consulta.Where(producto => producto.StockActual > 0),
                    "agotado" => consulta.Where(producto => producto.StockActual == 0),
                    "bajo" => consulta.Where(producto => producto.StockActual <= producto.StockMinimo),
                    _ => consulta
                };

                var total = await consulta.CountAsync();
                var totalPaginas = (int)Math.Ceiling(total / (double)tamanoPagina);
                pagina = Math.Min(pagina.Value, Math.Max(totalPaginas, 1));
                var elementos = await consulta
                    .OrderBy(producto => producto.Nombre)
                    .ThenBy(producto => producto.IdProducto)
                    .Skip((pagina.Value - 1) * tamanoPagina)
                    .Take(tamanoPagina)
                    .Select(producto => new
                    {
                        producto.IdProducto,
                        producto.SKU,
                        producto.Nombre,
                        producto.IdCategoria,
                        Categoria = producto.Categoria == null ? null : producto.Categoria.Nombre,
                        producto.Precio,
                        producto.MargenPorcentaje,
                        producto.CostoUnitario,
                        producto.StockActual,
                        producto.StockMinimo,
                        producto.Estado
                    })
                    .ToListAsync();

                return Ok(new { elementos, total, pagina, tamanoPagina, totalPaginas });
            }

            var productos = await _productoService.ObtenerTodosAsync();

            var resultado = productos.Select(p => new
            {
                p.IdProducto,
                p.SKU,
                p.Nombre,
                p.IdCategoria,
                Categoria = p.Categoria?.Nombre,
                p.Precio,
                p.MargenPorcentaje,
                p.CostoUnitario,
                p.StockActual,
                p.StockMinimo,
                p.Estado
            });

            return Ok(resultado);
        }

        [HttpGet("{id}")]
        [Authorize(Policy = "InventarioLectura")]
        public async Task<IActionResult> ObtenerPorId(int id)
        {
            var producto = await _productoService.ObtenerPorIdAsync(id);

            if (producto == null)
                return NotFound(new
                {
                    success = false,
                    message = "Producto no encontrado."
                });

            return Ok(new
            {
                producto.IdProducto,
                producto.SKU,
                producto.Nombre,
                producto.IdCategoria,
                Categoria = producto.Categoria?.Nombre,
                producto.Precio,
                producto.MargenPorcentaje,
                producto.CostoUnitario,
                producto.StockActual,
                producto.StockMinimo,
                producto.Estado
            });
        }

        [HttpGet("categorias")]
        [Authorize(Policy = "InventarioLectura")]
        public async Task<IActionResult> ObtenerCategorias()
        {
            var categorias = await _productoService.ObtenerCategoriasAsync();

            return Ok(categorias.Select(c => new
            {
                c.IdCategoria,
                c.Nombre
            }));
        }

        [HttpPost]
        [Authorize(Policy = "ProductosGestion")]
        public async Task<IActionResult> Crear([FromBody] Producto producto)
        {
            if (producto.MargenPorcentaje != 45m &&
                !(await _authorizationService.AuthorizeAsync(User, "FinanzasGestionMargenes")).Succeeded)
                return Forbid();

            var resultado = await _productoService.CrearAsync(producto);

            if (!resultado.Success)
            {
                return BadRequest(new
                {
                    success = false,
                    message = resultado.Message
                });
            }

            await RegistrarAuditoriaAsync("INSERT", resultado.Producto!.IdProducto);
            return Ok(new
            {
                success = true,
                message = resultado.Message,
                idProducto = resultado.Producto!.IdProducto
            });
        }

        [HttpPut("{id}")]
        [Authorize(Policy = "ProductosGestion")]
        public async Task<IActionResult> Actualizar(
            int id,
            [FromBody] Producto producto)
        {
            var margenActual = await _context.Productos
                .AsNoTracking()
                .Where(item => item.IdProducto == id)
                .Select(item => (decimal?)item.MargenPorcentaje)
                .SingleOrDefaultAsync();

            if (margenActual.HasValue &&
                producto.MargenPorcentaje != margenActual.Value &&
                !(await _authorizationService.AuthorizeAsync(User, "FinanzasGestionMargenes")).Succeeded)
                return Forbid();

            var resultado =
                await _productoService.ActualizarAsync(id, producto);

            if (!resultado.Success)
            {
                return BadRequest(new
                {
                    success = false,
                    message = resultado.Message
                });
            }

            await RegistrarAuditoriaAsync("UPDATE", id);
            return Ok(new
            {
                success = true,
                message = resultado.Message
            });
        }

        private async Task RegistrarAuditoriaAsync(string operacion, int productoId)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId))
                return;

            _context.Bitacoras.Add(new Bitacora
            {
                IdUsuario = usuarioId,
                TablaAfectada = "Producto",
                TipoOperacion = operacion,
                IdRegistro = productoId,
                IP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                FechaHora = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }
    }
}