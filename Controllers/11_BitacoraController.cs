using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;

namespace SIGIPP.Controllers
{
    [Authorize(Policy = "BitacoraConsulta")]
    [ApiController]
    [Route("api/bitacora")]
    public class BitacoraController : ControllerBase
    {
        private readonly SIGIPPContext _context;

        public BitacoraController(SIGIPPContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Obtener(
            [FromQuery] DateTime? desde,
            [FromQuery] DateTime? hasta,
            [FromQuery] int? usuarioId,
            [FromQuery] string? accion,
            [FromQuery] string? tabla,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 15)
        {
            if (pagina < 1 || (desde.HasValue && hasta.HasValue && desde.Value.Date > hasta.Value.Date))
                return BadRequest(new { message = "Revise el rango de fechas y el número de página." });

            tamanoPagina = Math.Clamp(tamanoPagina, 1, 100);
            var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var query = _context.Bitacoras.AsNoTracking().AsQueryable();

            if (desde.HasValue)
                query = query.Where(log => log.FechaHora >= desde.Value.Date);
            if (hasta.HasValue && hasta.Value.Date < DateTime.MaxValue.Date)
            {
                var hastaExclusivo = hasta.Value.Date.AddDays(1);
                query = query.Where(log => log.FechaHora < hastaExclusivo);
            }
            if (usuarioId.HasValue)
                query = query.Where(log => log.IdUsuario == usuarioId.Value);
            if (!string.IsNullOrWhiteSpace(tabla))
                query = query.Where(log => log.TablaAfectada == tabla);

            accion = accion?.Trim().ToUpperInvariant();
            if (accion is "ENTRY" or "EXIT" or "ADJUST")
            {
                var tipoMovimiento = accion switch
                {
                    "ENTRY" => "Entrada",
                    "EXIT" => "Salida",
                    _ => "Ajuste"
                };
                query = query.Where(log =>
                    log.TablaAfectada == "MovimientoInventario" &&
                    _context.MovimientosInventario.Any(movimiento =>
                        movimiento.IdMovimiento == log.IdRegistro &&
                        movimiento.TipoMovimiento == tipoMovimiento));
            }
            else if (!string.IsNullOrWhiteSpace(accion))
            {
                query = query.Where(log => log.TipoOperacion == accion);
            }

            var total = await query.CountAsync();
            var totalRegistros = await _context.Bitacoras.CountAsync();
            var accesosEsteMes = await _context.Bitacoras.CountAsync(log =>
                log.TipoOperacion == "LOGIN" && log.FechaHora >= inicioMes);
            var movimientosRegistrados = await _context.Bitacoras.CountAsync(log =>
                log.TablaAfectada == "MovimientoInventario");
            var cambiosUsuarios = await _context.Bitacoras.CountAsync(log =>
                log.TablaAfectada == "Usuario" && log.TipoOperacion != "LOGIN");

            var logs = await query
                .Include(log => log.Usuario)
                .ThenInclude(usuario => usuario!.Rol)
                .OrderByDescending(log => log.FechaHora)
                .ThenByDescending(log => log.IdBitacora)
                .Skip((pagina - 1) * tamanoPagina)
                .Take(tamanoPagina)
                .ToListAsync();

            var idsMovimientos = logs
                .Where(log => log.TablaAfectada == "MovimientoInventario")
                .Select(log => log.IdRegistro)
                .ToArray();
            var movimientos = await _context.MovimientosInventario
                .AsNoTracking()
                .Where(movimiento => idsMovimientos.Contains(movimiento.IdMovimiento))
                .Include(movimiento => movimiento.Producto)
                .ToDictionaryAsync(movimiento => movimiento.IdMovimiento);

            var idsUsuariosObjetivo = logs
                .Where(log => log.TablaAfectada == "Usuario" && log.TipoOperacion != "LOGIN")
                .Select(log => log.IdRegistro)
                .Distinct()
                .ToArray();
            var usuariosObjetivo = await _context.Usuarios
                .AsNoTracking()
                .Where(usuario => idsUsuariosObjetivo.Contains(usuario.IdUsuario))
                .ToDictionaryAsync(usuario => usuario.IdUsuario, usuario => usuario.Nombre);
            var idsProductos = logs
                .Where(log => log.TablaAfectada == "Producto")
                .Select(log => log.IdRegistro)
                .Distinct()
                .ToArray();
            var productos = await _context.Productos
                .AsNoTracking()
                .Where(producto => idsProductos.Contains(producto.IdProducto))
                .ToDictionaryAsync(producto => producto.IdProducto, producto => new { producto.Nombre, producto.SKU });
            var idsRoles = logs
                .Where(log => log.TablaAfectada == "Rol")
                .Select(log => log.IdRegistro)
                .Distinct()
                .ToArray();
            var roles = await _context.Roles
                .AsNoTracking()
                .Where(role => idsRoles.Contains(role.IdRol))
                .ToDictionaryAsync(role => role.IdRol, role => role.NombreRol);

            var resultado = logs.Select(log =>
            {
                movimientos.TryGetValue(log.IdRegistro, out var movimiento);
                usuariosObjetivo.TryGetValue(log.IdRegistro, out var usuarioObjetivo);
                productos.TryGetValue(log.IdRegistro, out var productoObjetivo);
                roles.TryGetValue(log.IdRegistro, out var rolObjetivo);
                var accionLog = movimiento == null
                    ? log.TipoOperacion
                    : movimiento.TipoMovimiento switch
                    {
                        "Entrada" => "ENTRY",
                        "Salida" => "EXIT",
                        "Ajuste" => "ADJUST",
                        _ => log.TipoOperacion
                    };
                var detalle = movimiento != null
                    ? $"{movimiento.TipoMovimiento} de {movimiento.Cantidad} unidad(es) de {movimiento.Producto?.Nombre ?? "producto desconocido"} (SKU: {movimiento.Producto?.SKU ?? "N/D"}). Motivo: {movimiento.Motivo}. Stock resultante: {movimiento.StockResultante}."
                    : log.TablaAfectada == "Usuario" && log.TipoOperacion == "LOGIN"
                        ? $"Inicio de sesión exitoso. Rol: {log.Usuario?.Rol?.NombreRol ?? "Sin rol"}."
                        : log.TablaAfectada == "Usuario"
                            ? $"{DescribirOperacion(log.TipoOperacion)} cuenta de {usuarioObjetivo ?? $"usuario #{log.IdRegistro}"}."
                            : log.TablaAfectada == "Producto" && productoObjetivo != null
                                ? $"{DescribirOperacion(log.TipoOperacion)} producto {productoObjetivo.Nombre} (SKU: {productoObjetivo.SKU})."
                                : log.TablaAfectada == "Rol"
                                    ? $"{DescribirOperacion(log.TipoOperacion)} rol {rolObjetivo ?? $"rol #{log.IdRegistro}"}."
                                : log.TablaAfectada == "OrdenCompra" && log.TipoOperacion == "UPDATE"
                                    ? $"Registró recepción de compra para orden #{log.IdRegistro}."
                                : $"{DescribirOperacion(log.TipoOperacion)} registro #{log.IdRegistro}.";

                return new
                {
                    id = log.IdBitacora,
                    fecha = log.FechaHora,
                    usuarioId = log.IdUsuario,
                    usuario = log.Usuario?.Nombre ?? "Usuario no disponible",
                    ip = log.IP ?? "No disponible",
                    accion = accionLog,
                    tabla = log.TablaAfectada,
                    detalle
                };
            });

            var usuarios = await _context.Usuarios
                .AsNoTracking()
                .OrderBy(usuario => usuario.Nombre)
                .Select(usuario => new { id = usuario.IdUsuario, nombre = usuario.Nombre })
                .ToListAsync();

            return Ok(new
            {
                registros = resultado,
                total,
                pagina,
                tamanoPagina,
                totalPaginas = (int)Math.Ceiling(total / (double)tamanoPagina),
                resumen = new
                {
                    totalRegistros,
                    accesosEsteMes,
                    movimientosRegistrados,
                    cambiosUsuarios
                },
                usuarios
            });
        }

        private static string DescribirOperacion(string operacion)
        {
            return operacion switch
            {
                "CREATE" => "Creó",
                "INSERT" => "Registró",
                "UPDATE" => "Actualizó",
                "BLOCK" => "Bloqueó",
                "UNBLOCK" => "Activó",
                "DELETE" => "Desactivó",
                "ADJUST" => "Ajustó existencias mediante conteo físico en",
                "RECEIVE" => "Registró recepción de compra para",
                "LOGIN" => "Inició sesión en",
                "LOGIN_FAIL" => "Falló el inicio de sesión en",
                _ => operacion
            };
        }
    }
}
