using System.ComponentModel.DataAnnotations;

namespace SIGIPP.Models
{
    public class AjusteInventarioRequest
    {
        [Range(1, int.MaxValue)]
        public int IdProducto { get; set; }

        [Range(0, int.MaxValue)]
        public int StockContado { get; set; }

        [Required]
        [StringLength(180, MinimumLength = 3)]
        public string Motivo { get; set; } = string.Empty;
    }

    public class ProveedorRequest
    {
        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(30)]
        public string? Telefono { get; set; }

        [StringLength(150)]
        [EmailAddress]
        public string? Email { get; set; }

        [Range(0, 1)]
        public byte Estado { get; set; } = 1;
    }

    public class CrearOrdenCompraRequest
    {
        [Range(1, int.MaxValue)]
        public int IdProveedor { get; set; }

        [StringLength(250)]
        public string? Observaciones { get; set; }

        [MinLength(1)]
        public List<LineaOrdenCompraRequest> Lineas { get; set; } = [];
    }

    public class LineaOrdenCompraRequest
    {
        [Range(1, int.MaxValue)]
        public int IdProducto { get; set; }

        [Range(1, int.MaxValue)]
        public int CantidadSolicitada { get; set; }
    }

    public class RegistrarRecepcionRequest
    {
        [MinLength(1)]
        public List<LineaRecepcionRequest> Lineas { get; set; } = [];
    }

    public class LineaRecepcionRequest
    {
        [Range(1, int.MaxValue)]
        public int IdDetalleOrdenCompra { get; set; }

        [Range(1, int.MaxValue)]
        public int Cantidad { get; set; }
    }
}
