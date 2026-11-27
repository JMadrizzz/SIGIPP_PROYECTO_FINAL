using System.ComponentModel.DataAnnotations;

namespace SIGIPP.Models
{
    public class RolRequest
    {
        [Required]
        [StringLength(50)]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(200)]
        public string? Descripcion { get; set; }

        public List<string> Permisos { get; set; } = [];
    }
}
