using System.Data;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;
using SIGIPP.Models;

namespace SIGIPP.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/inventario")]
    public class InventarioController : ControllerBase
    {
        private readonly SIGIPPContext _context;

        public InventarioController(SIGIPPContext context)
        {
            _context = context;
        }

        [HttpGet("productos")]
        [Authorize(Policy = "InventarioLectura")]
        public async Task<IActionResult> ObtenerProductos()
        {
            var productos = await _context.Productos
                .AsNoTracking()
                .Where(producto => producto.Estado == 1)
                .OrderBy(producto => producto.Nombre)
                .Select(producto => new
                {
                    producto.IdProducto,
                    producto.SKU,
                    producto.Nombre,
                    producto.StockActual,
                    producto.StockMinimo
                })
                .ToListAsync();

            return Ok(productos);
        }

        [HttpGet("proveedores")]
        [Authorize(Policy = "ProveedoresConsulta")]
        public async Task<IActionResult> ObtenerProveedores()
        {
            var proveedores = await _context.Proveedores
                .AsNoTracking()
                .Where(proveedor => proveedor.Estado == 1)
                .OrderBy(proveedor => proveedor.Nombre)
                .Select(proveedor => new
                {
                    proveedor.IdProveedor,
                    proveedor.Nombre
                })
                .ToListAsync();

            return Ok(proveedores);
        }

        [HttpGet("proveedores/administrar")]
        [Authorize(Policy = "ComprasGestion")]
        public async Task<IActionResult> ObtenerProveedoresAdministracion()
        {
            var proveedores = await _context.Proveedores
                .AsNoTracking()
                .OrderBy(proveedor => proveedor.Nombre)
                .Select(proveedor => new
                {
                    proveedor.IdProveedor,
                    proveedor.Nombre,
                    proveedor.Telefono,
                    proveedor.Email,
                    proveedor.Estado
                })
                .ToListAsync();

            return Ok(proveedores);
        }

        [HttpPost("proveedores")]
        [Authorize(Policy = "ComprasGestion")]
        public async Task<IActionResult> CrearProveedor([FromBody] ProveedorRequest request)
        {
            var nombre = request.Nombre.Trim();
            if (string.IsNullOrWhiteSpace(nombre))
                return BadRequest(new { message = "El nombre del proveedor es obligatorio." });

            var proveedor = new Proveedor
            {
                Nombre = nombre,
                Telefono = Limpiar(request.Telefono),
                Email = Limpiar(request.Email),
                Estado = 1
            };
            await using var transaction = await _context.Database.BeginTransactionAsync();
            _context.Proveedores.Add(proveedor);
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("Proveedor", "INSERT", proveedor.IdProveedor);
            await transaction.CommitAsync();

            return Ok(new { idProveedor = proveedor.IdProveedor, message = "Proveedor creado correctamente." });
        }

        [HttpPut("proveedores/{id:int}")]
        [Authorize(Policy = "ComprasGestion")]
        public async Task<IActionResult> ActualizarProveedor(int id, [FromBody] ProveedorRequest request)
        {
            var proveedor = await _context.Proveedores.FindAsync(id);
            if (proveedor == null)
                return NotFound(new { message = "No se encontró el proveedor." });

            var nombre = request.Nombre.Trim();
            if (string.IsNullOrWhiteSpace(nombre))
                return BadRequest(new { message = "El nombre del proveedor es obligatorio." });

            proveedor.Nombre = nombre;
            proveedor.Telefono = Limpiar(request.Telefono);
            proveedor.Email = Limpiar(request.Email);
            proveedor.Estado = request.Estado;
            await using var transaction = await _context.Database.BeginTransactionAsync();
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("Proveedor", "UPDATE", proveedor.IdProveedor);
            await transaction.CommitAsync();

            return Ok(new { message = "Proveedor actualizado correctamente." });
        }

        [HttpGet("movimientos")]
        [Authorize(Policy = "MovimientosConsulta")]
        public async Task<IActionResult> ObtenerMovimientos(
            [FromQuery] DateOnly? desde,
            [FromQuery] DateOnly? hasta,
            [FromQuery] string? tipo,
            [FromQuery] string? producto,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 50)
        {
            if (desde.HasValue && hasta.HasValue && desde > hasta)
                return BadRequest(new { message = "La fecha inicial no puede ser posterior a la fecha final." });

            pagina = Math.Max(1, pagina);
            tamanoPagina = Math.Clamp(tamanoPagina, 1, 100);

            var consulta = _context.MovimientosInventario.AsNoTracking().AsQueryable();
            if (desde.HasValue)
            {
                var fechaDesde = desde.Value.ToDateTime(TimeOnly.MinValue);
                consulta = consulta.Where(movimiento => movimiento.Fecha >= fechaDesde);
            }
            if (hasta.HasValue)
            {
                var fechaHastaExclusiva = hasta.Value.ToDateTime(TimeOnly.MinValue).AddDays(1);
                consulta = consulta.Where(movimiento => movimiento.Fecha < fechaHastaExclusiva);
            }
            if (!string.IsNullOrWhiteSpace(tipo))
                consulta = consulta.Where(movimiento => movimiento.TipoMovimiento == tipo.Trim());
            if (!string.IsNullOrWhiteSpace(producto))
            {
                var termino = producto.Trim();
                consulta = consulta.Where(movimiento =>
                    movimiento.Producto != null &&
                    (movimiento.Producto.Nombre.Contains(termino) ||
                     movimiento.Producto.SKU.Contains(termino)));
            }

            var total = await consulta.CountAsync();
            var totalPaginas = (int)Math.Ceiling(total / (double)tamanoPagina);
            pagina = Math.Min(pagina, Math.Max(totalPaginas, 1));
            var elementos = await consulta
                .OrderByDescending(movimiento => movimiento.Fecha)
                .ThenByDescending(movimiento => movimiento.IdMovimiento)
                .Skip((pagina - 1) * tamanoPagina)
                .Take(tamanoPagina)
                .Select(movimiento => new MovimientoInventarioResponse
                {
                    IdMovimiento = movimiento.IdMovimiento,
                    Fecha = movimiento.Fecha,
                    Producto = movimiento.Producto == null ? "Producto no disponible" : movimiento.Producto.Nombre,
                    SKU = movimiento.Producto == null ? string.Empty : movimiento.Producto.SKU,
                    TipoMovimiento = movimiento.TipoMovimiento,
                    Cantidad = movimiento.Cantidad,
                    StockResultante = movimiento.StockResultante,
                    Motivo = movimiento.Motivo,
                    Usuario = movimiento.Usuario == null ? "Usuario no disponible" : movimiento.Usuario.Nombre
                })
                .ToListAsync();

            var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var inicioMesSiguiente = inicioMes.AddMonths(1);
            var resumenMes = await _context.MovimientosInventario
                .AsNoTracking()
                .Where(movimiento => movimiento.Fecha >= inicioMes && movimiento.Fecha < inicioMesSiguiente)
                .GroupBy(_ => 1)
                .Select(grupo => new
                {
                    Entradas = grupo.Sum(movimiento =>
                        movimiento.TipoMovimiento == "Entrada" ? movimiento.Cantidad : 0),
                    Salidas = grupo.Sum(movimiento =>
                        movimiento.TipoMovimiento == "Salida" ? movimiento.Cantidad : 0),
                    Ajustes = grupo.Count(movimiento => movimiento.TipoMovimiento == "Ajuste")
                })
                .SingleOrDefaultAsync();

            var motivosAjuste = await _context.MovimientosInventario
                .AsNoTracking()
                .Where(movimiento =>
                    movimiento.Fecha >= inicioMes &&
                    movimiento.Fecha < inicioMesSiguiente &&
                    movimiento.TipoMovimiento == "Ajuste")
                .Select(movimiento => movimiento.Motivo)
                .ToListAsync();
            var diferenciaAjustes = motivosAjuste.Sum(motivo =>
            {
                var coincidencia = Regex.Match(motivo, @"diferencia\s+([+-]?\d+)", RegexOptions.IgnoreCase);
                return coincidencia.Success && int.TryParse(coincidencia.Groups[1].Value, out var diferencia)
                    ? diferencia
                    : 0;
            });

            return Ok(new
            {
                elementos,
                total,
                pagina,
                tamanoPagina,
                totalPaginas,
                kpis = new
                {
                    entradas = resumenMes?.Entradas ?? 0,
                    salidas = resumenMes?.Salidas ?? 0,
                    ajustes = resumenMes?.Ajustes ?? 0,
                    balance = (resumenMes?.Entradas ?? 0) - (resumenMes?.Salidas ?? 0) + diferenciaAjustes
                }
            });
        }

        [HttpPost("ajuste")]
        [Authorize(Policy = "InventarioAjuste")]
        public async Task<IActionResult> RegistrarAjuste([FromBody] AjusteInventarioRequest request)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized(new { message = "La sesión no contiene un usuario válido." });

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var producto = await _context.Productos
                .FirstOrDefaultAsync(item => item.IdProducto == request.IdProducto && item.Estado == 1);
            if (producto == null)
                return NotFound(new { message = "El producto no existe o está inactivo." });

            var stockAnterior = producto.StockActual;
            var diferencia = (long)request.StockContado - stockAnterior;
            if (diferencia == 0)
                return BadRequest(new { message = "El conteo coincide con el stock del sistema; no hay ajuste que registrar." });

            if (diferencia is > int.MaxValue or < -int.MaxValue)
                return BadRequest(new { message = "La diferencia supera la cantidad permitida para un ajuste." });

            producto.StockActual = request.StockContado;
            var movimiento = new MovimientoInventario
            {
                IdProducto = producto.IdProducto,
                IdUsuario = userId,
                TipoMovimiento = "Ajuste",
                Cantidad = (int)Math.Abs(diferencia),
                StockResultante = request.StockContado,
                Motivo = $"Conteo previo: {stockAnterior}; diferencia {(diferencia > 0 ? "+" : string.Empty)}{diferencia}. {request.Motivo.Trim()}",
                Fecha = DateTime.Now
            };
            _context.MovimientosInventario.Add(movimiento);
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("MovimientoInventario", "UPDATE", movimiento.IdMovimiento);
            await transaction.CommitAsync();

            return Ok(new
            {
                success = true,
                message = $"Conteo registrado. Existencia ajustada en {(diferencia > 0 ? "+" : string.Empty)}{diferencia}.",
                stockResultante = producto.StockActual,
                idMovimiento = movimiento.IdMovimiento
            });
        }

        [HttpGet("compras")]
        [Authorize(Policy = "ComprasGestion")]
        public async Task<IActionResult> ObtenerOrdenesCompra()
        {
            var ordenes = await _context.OrdenesCompra
                .AsNoTracking()
                .Include(orden => orden.Proveedor)
                .Include(orden => orden.Detalles)
                    .ThenInclude(detalle => detalle.Producto)
                .OrderByDescending(orden => orden.FechaCreacion)
                .Select(orden => new
                {
                    orden.IdOrdenCompra,
                    orden.IdProveedor,
                    proveedor = orden.Proveedor == null ? "Proveedor no disponible" : orden.Proveedor.Nombre,
                    orden.FechaCreacion,
                    orden.Estado,
                    orden.Observaciones,
                    lineas = orden.Detalles.Select(detalle => new
                    {
                        detalle.IdDetalleOrdenCompra,
                        detalle.IdProducto,
                        producto = detalle.Producto == null ? "Producto no disponible" : detalle.Producto.Nombre,
                        sku = detalle.Producto == null ? string.Empty : detalle.Producto.SKU,
                        detalle.CantidadSolicitada,
                        detalle.CantidadRecibida,
                        detalle.CostoUnitario
                    })
                })
                .ToListAsync();

            return Ok(ordenes);
        }

        [HttpPost("compras")]
        [Authorize(Policy = "ComprasGestion")]
        public async Task<IActionResult> CrearOrdenCompra([FromBody] CrearOrdenCompraRequest request)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized(new { message = "La sesión no contiene un usuario válido." });

            if (request.Lineas.Count == 0 ||
                request.Lineas.Select(linea => linea.IdProducto).Distinct().Count() != request.Lineas.Count)
                return BadRequest(new { message = "Agregue al menos un producto y no repita productos en la orden." });

            var proveedorExiste = await _context.Proveedores
                .AnyAsync(proveedor => proveedor.IdProveedor == request.IdProveedor && proveedor.Estado == 1);
            if (!proveedorExiste)
                return BadRequest(new { message = "Seleccione un proveedor activo." });

            var idsProductos = request.Lineas.Select(linea => linea.IdProducto).ToArray();
            var preciosProductosActivos = await _context.Productos
                .Where(producto => idsProductos.Contains(producto.IdProducto) && producto.Estado == 1)
                .Select(producto => new { producto.IdProducto, producto.Precio })
                .ToDictionaryAsync(producto => producto.IdProducto, producto => producto.Precio);
            if (preciosProductosActivos.Count != idsProductos.Length)
                return BadRequest(new { message = "Uno o más productos no existen o están inactivos." });

            var orden = new OrdenCompra
            {
                IdProveedor = request.IdProveedor,
                IdUsuario = userId,
                FechaCreacion = DateTime.Now,
                Estado = "Pendiente",
                Observaciones = Limpiar(request.Observaciones),
                Detalles = request.Lineas.Select(linea => new DetalleOrdenCompra
                {
                    IdProducto = linea.IdProducto,
                    CantidadSolicitada = linea.CantidadSolicitada,
                    CostoUnitario = preciosProductosActivos[linea.IdProducto]
                }).ToList()
            };
            await using var transaction = await _context.Database.BeginTransactionAsync();
            _context.OrdenesCompra.Add(orden);
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("OrdenCompra", "INSERT", orden.IdOrdenCompra);
            await transaction.CommitAsync();

            return Ok(new { idOrdenCompra = orden.IdOrdenCompra, message = "Orden de compra creada correctamente." });
        }

        [HttpPost("compras/{id:int}/recepciones")]
        [Authorize(Policy = "ComprasGestion")]
        public async Task<IActionResult> RegistrarRecepcion(int id, [FromBody] RegistrarRecepcionRequest request)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized(new { message = "La sesión no contiene un usuario válido." });

            if (request.Lineas.Count == 0 ||
                request.Lineas.Select(linea => linea.IdDetalleOrdenCompra).Distinct().Count() != request.Lineas.Count)
                return BadRequest(new { message = "Indique al menos una línea y no la repita en la misma recepción." });

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var orden = await _context.OrdenesCompra
                .Include(item => item.Detalles)
                .FirstOrDefaultAsync(item => item.IdOrdenCompra == id);
            if (orden == null)
                return NotFound(new { message = "No se encontró la orden de compra." });
            if (orden.Estado is "Recibida" or "Cancelada")
                return BadRequest(new { message = "La orden ya está cerrada y no admite recepciones." });

            foreach (var recepcion in request.Lineas)
            {
                var detalle = orden.Detalles.FirstOrDefault(item =>
                    item.IdDetalleOrdenCompra == recepcion.IdDetalleOrdenCompra);
                if (detalle == null)
                    return BadRequest(new { message = "Una línea de recepción no pertenece a esta orden." });

                var pendiente = detalle.CantidadSolicitada - detalle.CantidadRecibida;
                if (recepcion.Cantidad > pendiente)
                    return BadRequest(new
                    {
                        message = $"La recepción supera la cantidad pendiente del producto #{detalle.IdProducto}.",
                        cantidadPendiente = pendiente
                    });

                var producto = await _context.Productos
                    .FirstOrDefaultAsync(item => item.IdProducto == detalle.IdProducto && item.Estado == 1);
                if (producto == null)
                    return BadRequest(new { message = $"El producto #{detalle.IdProducto} ya no está activo." });

                if ((long)producto.StockActual + recepcion.Cantidad > int.MaxValue)
                    return BadRequest(new { message = "La recepción supera la capacidad de stock permitida." });

                producto.StockActual += recepcion.Cantidad;
                detalle.CantidadRecibida += recepcion.Cantidad;
                var movimiento = new MovimientoInventario
                {
                    IdProducto = producto.IdProducto,
                    IdUsuario = userId,
                    IdProveedor = orden.IdProveedor,
                    TipoMovimiento = "Entrada",
                    Cantidad = recepcion.Cantidad,
                    StockResultante = producto.StockActual,
                    Motivo = $"Recepción orden #{orden.IdOrdenCompra}. Costo unitario: {detalle.CostoUnitario:C2}.",
                    Fecha = DateTime.Now
                };
                _context.MovimientosInventario.Add(movimiento);
                await _context.SaveChangesAsync();
                await RegistrarAuditoriaAsync("MovimientoInventario", "INSERT", movimiento.IdMovimiento);
            }

            orden.Estado = orden.Detalles.All(detalle =>
                detalle.CantidadRecibida == detalle.CantidadSolicitada)
                ? "Recibida"
                : "Parcial";
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("OrdenCompra", "UPDATE", orden.IdOrdenCompra);
            await transaction.CommitAsync();

            return Ok(new { message = "Recepción registrada; el inventario refleja solo las unidades recibidas.", estado = orden.Estado });
        }

        [HttpPost("entrada")]
        [Authorize(Policy = "RegistrarEntrada")]
        public Task<IActionResult> RegistrarEntrada([FromBody] MovimientoInventarioRequest request)
        {
            return RegistrarMovimiento(request, "Entrada");
        }

        [HttpPost("salida")]
        [Authorize(Policy = "RegistrarSalida")]
        public Task<IActionResult> RegistrarSalida([FromBody] MovimientoInventarioRequest request)
        {
            return RegistrarMovimiento(request, "Salida");
        }

        private async Task<IActionResult> RegistrarMovimiento(
            MovimientoInventarioRequest request,
            string tipoMovimiento)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Revise los datos del movimiento." });

            var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(userIdValue, out var userId))
                return Unauthorized(new { success = false, message = "La sesión no contiene un usuario válido." });

            var motivo = request.Motivo.Trim();
            if (string.IsNullOrWhiteSpace(motivo))
                return BadRequest(new { success = false, message = "El motivo del movimiento es obligatorio." });

            if (request.Fecha is { } fecha &&
                (fecha < new DateTime(1753, 1, 1) || fecha > new DateTime(9999, 12, 31, 23, 59, 59, 997)))
                return BadRequest(new { success = false, message = "La fecha del movimiento no es válida." });

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var producto = await _context.Productos
                .FirstOrDefaultAsync(item => item.IdProducto == request.IdProducto && item.Estado == 1);
            if (producto == null)
                return NotFound(new { success = false, message = "El producto no existe o está inactivo." });

            if (tipoMovimiento == "Entrada" && request.IdProveedor is null)
                return BadRequest(new { success = false, message = "Seleccione un proveedor para registrar la entrada." });

            if (request.IdProveedor is { } idProveedor)
            {
                var proveedorExiste = await _context.Proveedores
                    .AnyAsync(proveedor => proveedor.IdProveedor == idProveedor && proveedor.Estado == 1);
                if (!proveedorExiste)
                    return BadRequest(new { success = false, message = "El proveedor seleccionado no existe o está inactivo." });
            }

            if (tipoMovimiento == "Salida" && request.Cantidad > producto.StockActual)
                return BadRequest(new
                {
                    success = false,
                    message = "Inventario insuficiente para registrar la salida.",
                    stockResultante = producto.StockActual
                });

            var stockActualizado = tipoMovimiento == "Entrada"
                ? (long)producto.StockActual + request.Cantidad
                : (long)producto.StockActual - request.Cantidad;
            if (stockActualizado > int.MaxValue)
                return BadRequest(new { success = false, message = "La cantidad supera la capacidad de stock permitida." });

            producto.StockActual = (int)stockActualizado;
            var movimiento = new MovimientoInventario
            {
                IdProducto = producto.IdProducto,
                IdUsuario = userId,
                IdProveedor = tipoMovimiento == "Entrada" ? request.IdProveedor : null,
                TipoMovimiento = tipoMovimiento,
                Cantidad = request.Cantidad,
                StockResultante = (int)stockActualizado,
                Motivo = motivo,
                Fecha = request.Fecha ?? DateTime.Now
            };
            _context.MovimientosInventario.Add(movimiento);
            await _context.SaveChangesAsync();

            _context.Bitacoras.Add(new Bitacora
            {
                IdUsuario = userId,
                TablaAfectada = "MovimientoInventario",
                TipoOperacion = "INSERT",
                IdRegistro = movimiento.IdMovimiento,
                IP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                FechaHora = DateTime.Now
            });
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                success = true,
                message = $"Movimiento de {tipoMovimiento.ToLowerInvariant()} registrado correctamente.",
                stockResultante = producto.StockActual,
                idMovimiento = movimiento.IdMovimiento
            });
        }

        private static string? Limpiar(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private async Task RegistrarAuditoriaAsync(string tabla, string operacion, int idRegistro)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return;

            _context.Bitacoras.Add(new Bitacora
            {
                IdUsuario = userId,
                TablaAfectada = tabla,
                TipoOperacion = operacion,
                IdRegistro = idRegistro,
                IP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                FechaHora = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }
    }

    public class MovimientoInventarioRequest
    {
        [Range(1, int.MaxValue)]
        public int IdProducto { get; set; }
        [Range(1, int.MaxValue)]
        public int? IdProveedor { get; set; }
        [Range(1, int.MaxValue)]
        public int Cantidad { get; set; }
        [Required]
        [StringLength(250)]
        public string Motivo { get; set; } = string.Empty;
        public DateTime? Fecha { get; set; }
    }

    public class MovimientoInventarioResponse
    {
        public int IdMovimiento { get; set; }
        public DateTime Fecha { get; set; }
        public string Producto { get; set; } = string.Empty;
        public string SKU { get; set; } = string.Empty;
        public string TipoMovimiento { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public int StockResultante { get; set; }
        public string Motivo { get; set; } = string.Empty;
        public string Usuario { get; set; } = string.Empty;
    }
}
