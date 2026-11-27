using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;
using SIGIPP.Models;

namespace SIGIPP.Controllers
{
    [Authorize(Policy = "UsuariosGestion")]
    [Route("api/[controller]")]
    [ApiController]
    public class UsuariosController : ControllerBase
    {
        private readonly SIGIPPContext _context;

        public UsuariosController(SIGIPPContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> ObtenerTodos()
        {
            var usuarios = await _context.Usuarios
                .AsNoTracking()
                .Include(usuario => usuario.Rol)
                .OrderBy(usuario => usuario.Nombre)
                .ToListAsync();

            var ids = usuarios.Select(usuario => usuario.IdUsuario).ToArray();
            var accesos = await _context.Bitacoras
                .AsNoTracking()
                .Where(bitacora => ids.Contains(bitacora.IdUsuario) && bitacora.TipoOperacion == "LOGIN")
                .GroupBy(bitacora => bitacora.IdUsuario)
                .Select(grupo => new
                {
                    IdUsuario = grupo.Key,
                    UltimoAcceso = grupo.Max(bitacora => bitacora.FechaHora)
                })
                .ToDictionaryAsync(item => item.IdUsuario, item => (DateTime?)item.UltimoAcceso);

            return Ok(usuarios.Select(usuario => new
            {
                id = usuario.IdUsuario,
                nombre = usuario.Nombre,
                correo = usuario.Email,
                idRol = usuario.IdRol,
                rol = usuario.Rol?.NombreRol ?? "Sin rol",
                estado = usuario.Estado,
                ultimoAcceso = accesos.GetValueOrDefault(usuario.IdUsuario)
            }));
        }

        [HttpGet("roles")]
        public async Task<IActionResult> ObtenerRoles()
        {
            var roles = await _context.Roles
                .AsNoTracking()
                .OrderBy(rol => rol.NombreRol)
                .Select(rol => new { id = rol.IdRol, nombre = rol.NombreRol, descripcion = rol.Descripcion })
                .ToListAsync();

            return Ok(roles);
        }

        [HttpPost]
        public async Task<IActionResult> Crear([FromBody] CrearUsuarioRequest request)
        {
            var email = request.Email.Trim();
            if (await _context.Usuarios.AnyAsync(usuario => usuario.Email == email))
                return Conflict(new { message = "Ya existe un usuario con ese correo electrónico." });

            var rol = await _context.Roles.FindAsync(request.IdRol);
            if (rol == null)
                return BadRequest(new { message = "Seleccione un rol válido." });

            var usuario = new Usuario
            {
                Nombre = request.Nombre.Trim(),
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                IdRol = request.IdRol,
                Estado = 1
            };

            await using var transaction = await _context.Database.BeginTransactionAsync();
            _context.Usuarios.Add(usuario);
            await _context.SaveChangesAsync();
            await RegistrarAuditoriaAsync("INSERT", usuario.IdUsuario);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new { id = usuario.IdUsuario, message = "Usuario creado correctamente." });
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Actualizar(int id, [FromBody] ActualizarUsuarioRequest request)
        {
            var usuario = await _context.Usuarios
                .Include(item => item.Rol)
                .FirstOrDefaultAsync(item => item.IdUsuario == id);

            if (usuario == null)
                return NotFound(new { message = "No se encontró el usuario." });

            var email = request.Email.Trim();
            if (await _context.Usuarios.AnyAsync(item => item.IdUsuario != id && item.Email == email))
                return Conflict(new { message = "Ya existe un usuario con ese correo electrónico." });

            var rol = await _context.Roles.FindAsync(request.IdRol);
            if (rol == null)
                return BadRequest(new { message = "Seleccione un rol válido." });

            var currentUserId = ObtenerIdUsuarioActual();
            var selfUpdate = currentUserId == id;
            if (selfUpdate && request.IdRol != usuario.IdRol)
                return BadRequest(new { message = "No puede cambiar su propio rol." });

            if (EsAdministradorActivo(usuario) &&
                (request.IdRol != usuario.IdRol || usuario.Estado != 1) &&
                !await HayOtroAdministradorActivoAsync(id))
                return BadRequest(new { message = "No se puede quitar el último administrador activo del sistema." });

            usuario.Nombre = request.Nombre.Trim();
            usuario.Email = email;
            usuario.IdRol = request.IdRol;
            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                if (request.Password.Length < 8)
                    return BadRequest(new { message = "La contraseña debe tener al menos 8 caracteres." });

                usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            }

            _context.Bitacoras.Add(CrearRegistroAuditoria("UPDATE", id));
            await _context.SaveChangesAsync();

            return Ok(new { message = "Usuario actualizado correctamente." });
        }

        [HttpPut("{id:int}/estado")]
        public async Task<IActionResult> CambiarEstado(int id, [FromBody] CambiarEstadoUsuarioRequest request)
        {
            var usuario = await _context.Usuarios
                .Include(item => item.Rol)
                .FirstOrDefaultAsync(item => item.IdUsuario == id);

            if (usuario == null)
                return NotFound(new { message = "No se encontró el usuario." });

            var currentUserId = ObtenerIdUsuarioActual();
            if (currentUserId == id && request.Estado != 1)
                return BadRequest(new { message = "No puede bloquear ni desactivar su propia cuenta." });

            if (EsAdministradorActivo(usuario) && request.Estado != 1 &&
                !await HayOtroAdministradorActivoAsync(id))
                return BadRequest(new { message = "No se puede dejar el sistema sin un administrador activo." });

            if (usuario.Estado == request.Estado)
                return Ok(new { message = "La cuenta ya se encuentra en ese estado." });

            var operacion = request.Estado == 1 ? "UNBLOCK" : "BLOCK";
            usuario.Estado = request.Estado;
            _context.Bitacoras.Add(CrearRegistroAuditoria(operacion, id));
            await _context.SaveChangesAsync();

            return Ok(new { message = request.Estado == 1 ? "Cuenta activada correctamente." : "Cuenta bloqueada correctamente." });
        }

        private int ObtenerIdUsuarioActual()
        {
            return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
        }

        private static bool EsAdministradorActivo(Usuario usuario)
        {
            return usuario.Estado == 1 && usuario.Rol?.NombreRol == "Administrador";
        }

        private Task<bool> HayOtroAdministradorActivoAsync(int usuarioId)
        {
            return _context.Usuarios
                .AnyAsync(usuario => usuario.IdUsuario != usuarioId &&
                    usuario.Estado == 1 &&
                    usuario.Rol != null &&
                    usuario.Rol.NombreRol == "Administrador");
        }

        private Task RegistrarAuditoriaAsync(string operacion, int usuarioId)
        {
            _context.Bitacoras.Add(CrearRegistroAuditoria(operacion, usuarioId));
            return Task.CompletedTask;
        }

        private Bitacora CrearRegistroAuditoria(string operacion, int usuarioId)
        {
            return new Bitacora
            {
                IdUsuario = ObtenerIdUsuarioActual(),
                TablaAfectada = "Usuario",
                TipoOperacion = operacion,
                IdRegistro = usuarioId,
                IP = HttpContext.Connection.RemoteIpAddress?.ToString(),
                FechaHora = DateTime.Now
            };
        }
    }
}
