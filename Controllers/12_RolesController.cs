using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;
using SIGIPP.Models;
using SIGIPP.Services;

namespace SIGIPP.Controllers
{
    [Authorize(Policy = "RolesGestion")]
    [ApiController]
    [Route("api/roles")]
    public class RolesController : ControllerBase
    {
        private readonly SIGIPPContext _context;

        public RolesController(SIGIPPContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerTodos()
        {
            var roles = await _context.Roles
                .AsNoTracking()
                .Include(role => role.Permisos)
                    .ThenInclude(grant => grant.Permiso)
                .Include(role => role.Usuarios)
                .OrderBy(role => role.NombreRol)
                .Select(role => new
                {
                    id = role.IdRol,
                    nombre = role.NombreRol,
                    descripcion = role.Descripcion,
                    usuariosAsignados = role.Usuarios.Count,
                    esSistema = role.NombreRol == "Administrador",
                    permisos = role.Permisos
                        .Where(grant => grant.Permiso != null)
                        .Select(grant => grant.Permiso!.Codigo)
                        .ToList()
                })
                .ToListAsync();

            return Ok(roles);
        }

        [HttpGet("permisos")]
        public IActionResult ObtenerPermisos()
        {
            return Ok(PermissionCatalog.All);
        }

        [HttpPost]
        public async Task<IActionResult> Crear([FromBody] RolRequest request)
        {
            var nombre = request.Nombre.Trim();
            if (await _context.Roles.AnyAsync(role => role.NombreRol == nombre))
                return Conflict(new { message = "Ya existe un rol con ese nombre." });

            var permisos = await ObtenerPermisosSolicitadosAsync(request.Permisos);
            if (permisos == null)
                return BadRequest(new { message = "La selección contiene permisos no reconocidos." });

            var dependenciasValidas = ValidarDependencias(permisos);
            if (dependenciasValidas != null)
                return BadRequest(new { message = dependenciasValidas });
            if (ContienePermisoAdministrativo(permisos))
                return BadRequest(new { message = "Los permisos de administración de usuarios y roles están reservados al rol Administrador." });

            var role = new Rol { NombreRol = nombre, Descripcion = LimpiarDescripcion(request.Descripcion) };
            await using var transaction = await _context.Database.BeginTransactionAsync();
            _context.Roles.Add(role);
            await _context.SaveChangesAsync();
            AgregarPermisos(role.IdRol, permisos);
            await RegistrarAuditoriaAsync("INSERT", role.IdRol);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new { id = role.IdRol, message = "Rol creado correctamente." });
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Actualizar(int id, [FromBody] RolRequest request)
        {
            var role = await _context.Roles
                .Include(item => item.Permisos)
                    .ThenInclude(grant => grant.Permiso)
                .FirstOrDefaultAsync(item => item.IdRol == id);
            if (role == null)
                return NotFound(new { message = "No se encontró el rol." });

            var nombre = request.Nombre.Trim();
            if (await _context.Roles.AnyAsync(item => item.IdRol != id && item.NombreRol == nombre))
                return Conflict(new { message = "Ya existe un rol con ese nombre." });

            var permisos = await ObtenerPermisosSolicitadosAsync(request.Permisos);
            if (permisos == null)
                return BadRequest(new { message = "La selección contiene permisos no reconocidos." });

            if (role.NombreRol == "Administrador" && nombre != "Administrador")
                return BadRequest(new { message = "No se puede cambiar el nombre del rol Administrador." });

            if (role.NombreRol == "Administrador")
            {
                var todos = PermissionCatalog.All.Select(permission => permission.Code).ToHashSet(StringComparer.Ordinal);
                if (!permisos.SetEquals(todos))
                    return BadRequest(new { message = "El rol Administrador debe conservar todos los permisos del sistema." });
            }
            else
            {
                var dependenciasValidas = ValidarDependencias(permisos);
                if (dependenciasValidas != null)
                    return BadRequest(new { message = dependenciasValidas });
                if (ContienePermisoAdministrativo(permisos))
                    return BadRequest(new { message = "Los permisos de administración de usuarios y roles están reservados al rol Administrador." });
            }

            role.NombreRol = nombre;
            role.Descripcion = LimpiarDescripcion(request.Descripcion);
            var permisosActuales = role.Permisos
                .Where(grant => grant.Permiso != null)
                .ToDictionary(grant => grant.Permiso!.Codigo, StringComparer.Ordinal);
            _context.RolesPermisos.RemoveRange(role.Permisos
                .Where(grant => grant.Permiso != null && !permisos.Contains(grant.Permiso.Codigo)));
            AgregarPermisos(role.IdRol, permisos.Where(code => !permisosActuales.ContainsKey(code)));
            await RegistrarAuditoriaAsync("UPDATE", id);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Rol actualizado correctamente." });
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Eliminar(int id)
        {
            var role = await _context.Roles
                .Include(item => item.Usuarios)
                .Include(item => item.Permisos)
                .FirstOrDefaultAsync(item => item.IdRol == id);
            if (role == null)
                return NotFound(new { message = "No se encontró el rol." });
            if (role.NombreRol == "Administrador")
                return BadRequest(new { message = "El rol Administrador del sistema no se puede eliminar." });
            if (role.Usuarios.Count > 0)
                return BadRequest(new { message = "No se puede eliminar un rol que está asignado a usuarios. Cambie primero sus asignaciones." });

            await using var transaction = await _context.Database.BeginTransactionAsync();
            _context.RolesPermisos.RemoveRange(role.Permisos);
            _context.Roles.Remove(role);
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("DELETE", id);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return Ok(new { message = "Rol eliminado correctamente." });
        }

        private async Task<HashSet<string>?> ObtenerPermisosSolicitadosAsync(IEnumerable<string>? codigos)
        {
            var solicitados = (codigos ?? [])
                .Where(codigo => !string.IsNullOrWhiteSpace(codigo))
                .Select(codigo => codigo.Trim())
                .ToHashSet(StringComparer.Ordinal);

            var disponibles = await _context.Permisos
                .Where(permission => solicitados.Contains(permission.Codigo))
                .Select(permission => permission.Codigo)
                .ToListAsync();
            return disponibles.Count == solicitados.Count
                ? solicitados
                : null;
        }

        private void AgregarPermisos(int roleId, IEnumerable<string> codigos)
        {
            var permisosPorCodigo = _context.Permisos
                .Where(permission => codigos.Contains(permission.Codigo))
                .ToDictionary(permission => permission.Codigo, permission => permission.IdPermiso, StringComparer.Ordinal);
            foreach (var codigo in codigos)
                _context.RolesPermisos.Add(new RolPermiso { IdRol = roleId, IdPermiso = permisosPorCodigo[codigo] });
        }

        private static string? ValidarDependencias(IReadOnlySet<string> permisos)
        {
            if (permisos.Contains(PermissionCodes.ProductsManage) && !permisos.Contains(PermissionCodes.ProductsView))
                return "Gestionar productos requiere también el permiso de consulta de productos.";
            if (permisos.Contains(PermissionCodes.InventoryEntry) &&
                (!permisos.Contains(PermissionCodes.ProductsView) || !permisos.Contains(PermissionCodes.SuppliersView)))
                return "Registrar entradas requiere consulta de productos y proveedores.";
            if (permisos.Contains(PermissionCodes.InventoryExit) && !permisos.Contains(PermissionCodes.ProductsView))
                return "Registrar salidas requiere también el permiso de consulta de productos.";
            if (permisos.Contains(PermissionCodes.InventoryAdjust) && !permisos.Contains(PermissionCodes.ProductsView))
                return "Ajustar existencias requiere también el permiso de consulta de productos.";
            if (permisos.Contains(PermissionCodes.PurchasesManage) &&
                (!permisos.Contains(PermissionCodes.ProductsView) || !permisos.Contains(PermissionCodes.SuppliersView)))
                return "Gestionar compras requiere consulta de productos y proveedores.";
            return null;
        }

        private static bool ContienePermisoAdministrativo(IReadOnlySet<string> permisos)
        {
            return permisos.Contains(PermissionCodes.UsersManage) || permisos.Contains(PermissionCodes.RolesManage);
        }

        private static string? LimpiarDescripcion(string? descripcion)
        {
            return string.IsNullOrWhiteSpace(descripcion) ? null : descripcion.Trim();
        }

        private Task RegistrarAuditoriaAsync(string operacion, int roleId)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var usuarioId))
                return Task.CompletedTask;

            _context.Bitacoras.Add(new Bitacora
            {
                IdUsuario = usuarioId,
                TablaAfectada = "Rol",
                TipoOperacion = operacion,
                IdRegistro = roleId,
                IP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                FechaHora = DateTime.Now
            });

            return Task.CompletedTask;
        }
    }
}
