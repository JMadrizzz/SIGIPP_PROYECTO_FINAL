using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;
using SIGIPP.Models;
using SIGIPP.Services;
using System.Security.Claims;
using System.Threading.Tasks;

namespace SIGIPP.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly SIGIPPContext _context;

        public AuthController(IAuthService authService, SIGIPPContext context)
        {
            _authService = authService;
            _context = context;
        }

        [HttpGet("user")]
        [Authorize]
        public async Task<IActionResult> GetCurrentUser()
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized(new { message = "La sesión no contiene un usuario válido." });

            var usuario = await _context.Usuarios
                .AsNoTracking()
                .Include(user => user.Rol)
                    .ThenInclude(role => role!.Permisos)
                        .ThenInclude(grant => grant.Permiso)
                .FirstOrDefaultAsync(user => user.IdUsuario == userId);
            if (usuario == null || usuario.Estado != 1 || usuario.Rol == null)
                return Unauthorized(new { message = "La cuenta no está activa. Inicie sesión nuevamente." });

            return Ok(new
            {
                nombre = usuario.Nombre,
                rol = usuario.Rol.NombreRol,
                permisos = usuario.Rol.Permisos
                    .Where(grant => grant.Permiso != null)
                    .Select(grant => grant.Permiso!.Codigo)
                    .ToArray()
            });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginViewModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(new LoginResponse { Success = false, Message = "Datos inválidos" });

            var (success, message, user) = await _authService.AuthenticateAsync(model.Usuario, model.Password);

            if (!success || user == null)
                return Unauthorized(new LoginResponse { Success = false, Message = message });

            string ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.0";
            await _authService.RecordLoginAsync(user.IdUsuario, ip);

            var rol = user.Rol?.NombreRol ?? "Sin Rol";
            
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.IdUsuario.ToString()),
                new Claim(ClaimTypes.Name, user.Nombre),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim("IdRol", user.IdRol.ToString()),
                new Claim("NombreRol", rol)
            };

            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = System.DateTimeOffset.UtcNow.AddHours(8)
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(claimsIdentity),
                authProperties);

            return Ok(new LoginResponse
            {
                Success = true,
                Message = "Bienvenido " + user.Nombre,
                RedirectUrl = "/Dashboard"
            });
        }

        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Ok(new { success = true, message = "Sesión cerrada" });
        }
    }
}