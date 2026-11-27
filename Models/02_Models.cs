using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace SIGIPP.Models
{
    public class Rol
    {
        public int IdRol { get; set; }
        [Required]
        [StringLength(50)]
        public string NombreRol { get; set; } = string.Empty;
        [StringLength(200)]
        public string? Descripcion { get; set; }
        public ICollection<Usuario> Usuarios { get; set; } = new List<Usuario>();
        public ICollection<RolPermiso> Permisos { get; set; } = new List<RolPermiso>();
    }

    public class Permiso
    {
        public int IdPermiso { get; set; }
        [Required]
        [StringLength(60)]
        public string Codigo { get; set; } = string.Empty;
        [Required]
        [StringLength(100)]
        public string Nombre { get; set; } = string.Empty;
        [StringLength(250)]
        public string? Descripcion { get; set; }
        public ICollection<RolPermiso> Roles { get; set; } = new List<RolPermiso>();
    }

    public class RolPermiso
    {
        public int IdRol { get; set; }
        public Rol? Rol { get; set; }
        public int IdPermiso { get; set; }
        public Permiso? Permiso { get; set; }
    }

    public class Usuario
    {
        public int IdUsuario { get; set; }
        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;
        [Required]
        [StringLength(150)]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;
        [Required]
        [StringLength(255)]
        public string PasswordHash { get; set; } = string.Empty;
        [Required]
        public int IdRol { get; set; }
        public Rol? Rol { get; set; }
        public byte Estado { get; set; } = 1;
        public ICollection<MovimientoInventario> Movimientos { get; set; } = new List<MovimientoInventario>();
        public ICollection<Bitacora> Bitacoras { get; set; } = new List<Bitacora>();
    }

    public class Categoria
    {
        public int IdCategoria { get; set; }
        [Required]
        [StringLength(100)]
        public string Nombre { get; set; } = string.Empty;
        public byte Estado { get; set; } = 1;
        public ICollection<Producto> Productos { get; set; } = new List<Producto>();
    }

    public class Proveedor
    {
        public int IdProveedor { get; set; }
        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;
        [StringLength(30)]
        public string? Telefono { get; set; }
        [StringLength(150)]
        [EmailAddress]
        public string? Email { get; set; }
        public byte Estado { get; set; } = 1;
        public ICollection<MovimientoInventario> Movimientos { get; set; } = new List<MovimientoInventario>();
        public ICollection<OrdenCompra> OrdenesCompra { get; set; } = new List<OrdenCompra>();
    }

    public class Producto
    {
        public int IdProducto { get; set; }
        [Required]
        [StringLength(50)]
        public string SKU { get; set; } = string.Empty;
        [Required]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;
        [Required]
        public int IdCategoria { get; set; }
        public Categoria? Categoria { get; set; }
        [Required]
        public decimal Precio { get; set; }
        public decimal MargenPorcentaje { get; set; } = 45.00m;
        public decimal CostoUnitario { get; private set; }
        public int StockActual { get; set; } = 0;
        public int StockMinimo { get; set; } = 0;
        public byte Estado { get; set; } = 1;
        public ICollection<MovimientoInventario> Movimientos { get; set; } = new List<MovimientoInventario>();
    }

    public class MovimientoInventario
    {
        public int IdMovimiento { get; set; }
        [Required]
        public int IdProducto { get; set; }
        public Producto? Producto { get; set; }
        [Required]
        public int IdUsuario { get; set; }
        public Usuario? Usuario { get; set; }
        public int? IdProveedor { get; set; }
        public Proveedor? Proveedor { get; set; }
        [Required]
        [StringLength(20)]
        public string TipoMovimiento { get; set; } = string.Empty;
        [Required]
        public int Cantidad { get; set; }
        [Required]
        public int StockResultante { get; set; }
        [Required]
        [StringLength(250)]
        public string Motivo { get; set; } = string.Empty;
        [Required]
        public DateTime Fecha { get; set; }
    }

    public class OrdenCompra
    {
        public int IdOrdenCompra { get; set; }
        public int IdProveedor { get; set; }
        public Proveedor? Proveedor { get; set; }
        public int IdUsuario { get; set; }
        public Usuario? Usuario { get; set; }
        public DateTime FechaCreacion { get; set; }
        [Required]
        [StringLength(20)]
        public string Estado { get; set; } = "Pendiente";
        [StringLength(250)]
        public string? Observaciones { get; set; }
        public ICollection<DetalleOrdenCompra> Detalles { get; set; } = new List<DetalleOrdenCompra>();
    }

    public class DetalleOrdenCompra
    {
        public int IdDetalleOrdenCompra { get; set; }
        public int IdOrdenCompra { get; set; }
        public OrdenCompra? OrdenCompra { get; set; }
        public int IdProducto { get; set; }
        public Producto? Producto { get; set; }
        public int CantidadSolicitada { get; set; }
        public int CantidadRecibida { get; set; }
        public decimal CostoUnitario { get; set; }
    }

    public class Bitacora
    {
        public int IdBitacora { get; set; }
        [Required]
        public int IdUsuario { get; set; }
        public Usuario? Usuario { get; set; }
        [Required]
        [StringLength(100)]
        public string TablaAfectada { get; set; } = string.Empty;
        [Required]
        [StringLength(20)]
        public string TipoOperacion { get; set; } = string.Empty;
        [Required]
        public int IdRegistro { get; set; }
        [StringLength(45)]
        public string? IP { get; set; }
        [Required]
        public DateTime FechaHora { get; set; }
    }

    public class LoginViewModel
    {
        [Required(ErrorMessage = "El usuario es obligatorio.")]
        public string Usuario { get; set; } = string.Empty;
        [Required(ErrorMessage = "La contraseña es obligatoria.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;
    }

    public class LoginResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string? RedirectUrl { get; set; }
    }
}