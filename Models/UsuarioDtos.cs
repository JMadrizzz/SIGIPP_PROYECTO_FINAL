using System.ComponentModel.DataAnnotations;

namespace SIGIPP.Models
{
    public class CrearUsuarioRequest
    {
        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        [MinLength(8)]
        [StringLength(100)]
        public string Password { get; set; } = string.Empty;

        [Required]
        [Range(1, int.MaxValue)]
        public int IdRol { get; set; }
    }

    public class ActualizarUsuarioRequest
    {
        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;

        [Required]
        [StringLength(150)]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [StringLength(100)]
        public string? Password { get; set; }

        [Required]
        [Range(1, int.MaxValue)]
        public int IdRol { get; set; }
    }

    public class CambiarEstadoUsuarioRequest
    {
        [Range(0, 2)]
        public byte Estado { get; set; }
    }
}
