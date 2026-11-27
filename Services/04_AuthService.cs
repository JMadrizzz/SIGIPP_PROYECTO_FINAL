using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;
using SIGIPP.Models;
using System.Threading.Tasks;

namespace SIGIPP.Services
{
    public interface IAuthService
    {
        Task<(bool Success, string Message, Usuario? User)> AuthenticateAsync(string usuario, string password);
        Task<bool> RecordLoginAsync(int userId, string ip);
    }

    public class AuthService : IAuthService
    {
        private readonly SIGIPPContext _context;

        public AuthService(SIGIPPContext context)
        {
            _context = context;
        }

        public async Task<(bool Success, string Message, Usuario? User)> AuthenticateAsync(string usuario, string password)
        {
            if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrWhiteSpace(password))
                return (false, "Usuario y contraseña requeridos", null);

            var usuarioDb = await _context.Usuarios
                .Include(u => u.Rol)
                .FirstOrDefaultAsync(u => u.Email == usuario || u.Nombre == usuario);

            if (usuarioDb == null)
                return (false, "Usuario no encontrado", null);

            if (usuarioDb.Estado != 1)
                return (false, "Cuenta bloqueada o inactiva. Contacte al administrador", null);

            var passwordHash = usuarioDb.PasswordHash;
            var isBcryptHash = passwordHash.StartsWith("$2", System.StringComparison.Ordinal);
            var validPassword = isBcryptHash
                ? BCrypt.Net.BCrypt.Verify(password, passwordHash)
                : passwordHash == password;

            if (!validPassword)
                return (false, "Contraseña incorrecta", null);

            if (!isBcryptHash)
            {
                usuarioDb.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
                await _context.SaveChangesAsync();
            }

            return (true, "Autenticación exitosa", usuarioDb);
        }

        public async Task<bool> RecordLoginAsync(int userId, string ip)
        {
            try
            {
                var bitacora = new Bitacora
                {
                    IdUsuario = userId,
                    TablaAfectada = "Usuario",
                    TipoOperacion = "LOGIN",
                    IP = ip,
                    IdRegistro = userId,
                    FechaHora = System.DateTime.Now
                };

                _context.Bitacoras.Add(bitacora);
                await _context.SaveChangesAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
