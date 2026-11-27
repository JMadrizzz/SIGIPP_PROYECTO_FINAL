using Microsoft.EntityFrameworkCore;
using SIGIPP.Models;

namespace SIGIPP.Data
{
    public class SIGIPPContext : DbContext
    {
        public SIGIPPContext(DbContextOptions<SIGIPPContext> options) : base(options)
        {
        }

        public DbSet<Rol> Roles { get; set; }
        public DbSet<Permiso> Permisos { get; set; }
        public DbSet<RolPermiso> RolesPermisos { get; set; }
        public DbSet<Usuario> Usuarios { get; set; }
        public DbSet<Categoria> Categorias { get; set; }
        public DbSet<Proveedor> Proveedores { get; set; }
        public DbSet<Producto> Productos { get; set; }
        public DbSet<MovimientoInventario> MovimientosInventario { get; set; }
        public DbSet<OrdenCompra> OrdenesCompra { get; set; }
        public DbSet<DetalleOrdenCompra> DetallesOrdenCompra { get; set; }
        public DbSet<Bitacora> Bitacoras { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configuración Rol
            modelBuilder.Entity<Rol>(entity =>
            {
                entity.ToTable("Rol");
                entity.HasKey(e => e.IdRol);
                entity.Property(e => e.NombreRol).IsRequired().HasMaxLength(50);
                entity.HasIndex(e => e.NombreRol).IsUnique();
            });

            modelBuilder.Entity<Permiso>(entity =>
            {
                entity.ToTable("Permiso");
                entity.HasKey(e => e.IdPermiso);
                entity.Property(e => e.Codigo).IsRequired().HasMaxLength(60);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Descripcion).HasMaxLength(250);
                entity.HasIndex(e => e.Codigo).IsUnique();
            });

            modelBuilder.Entity<RolPermiso>(entity =>
            {
                entity.ToTable("RolPermiso");
                entity.HasKey(e => new { e.IdRol, e.IdPermiso });
                entity.HasOne(e => e.Rol)
                    .WithMany(rol => rol.Permisos)
                    .HasForeignKey(e => e.IdRol)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Permiso)
                    .WithMany(permiso => permiso.Roles)
                    .HasForeignKey(e => e.IdPermiso)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // Configuración Usuario
            modelBuilder.Entity<Usuario>(entity =>
            {
                entity.ToTable("Usuario");
                entity.HasKey(e => e.IdUsuario);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(150);
                entity.HasIndex(e => e.Email).IsUnique();
                entity.Property(e => e.PasswordHash).IsRequired().HasMaxLength(255);
                entity.Property(e => e.Estado).HasColumnType("tinyint");
                entity.HasOne(e => e.Rol)
                    .WithMany(r => r.Usuarios)
                    .HasForeignKey(e => e.IdRol)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Configuración Categoria
            modelBuilder.Entity<Categoria>(entity =>
            {
                entity.ToTable("Categoria");
                entity.HasKey(e => e.IdCategoria);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(100);
                entity.HasIndex(e => e.Nombre).IsUnique();
                entity.Property(e => e.Estado).HasColumnType("tinyint");
            });

            // Configuración Proveedor
            modelBuilder.Entity<Proveedor>(entity =>
            {
                entity.ToTable("Proveedor");
                entity.HasKey(e => e.IdProveedor);
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Telefono).HasMaxLength(30);
                entity.Property(e => e.Email).HasMaxLength(150);
                entity.Property(e => e.Estado).HasColumnType("tinyint");
            });

            // Configuración Producto
            modelBuilder.Entity<Producto>(entity =>
            {
                entity.ToTable("Producto");
                entity.HasKey(e => e.IdProducto);
                entity.Property(e => e.SKU).IsRequired().HasMaxLength(50);
                entity.HasIndex(e => e.SKU).IsUnique();
                entity.Property(e => e.Nombre).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Precio).HasPrecision(10, 2);
                entity.Property(e => e.MargenPorcentaje).HasPrecision(5, 2);
                entity.Property(e => e.CostoUnitario)
                    .HasPrecision(12, 2)
                    .HasComputedColumnSql("CAST(ROUND((Precio * (1 - (MargenPorcentaje / 100.0))), 2) AS DECIMAL(12,2))", stored: true);
                entity.Property(e => e.Estado).HasColumnType("tinyint");
                entity.HasOne(e => e.Categoria)
                    .WithMany(c => c.Productos)
                    .HasForeignKey(e => e.IdCategoria)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Configuración MovimientoInventario
            modelBuilder.Entity<MovimientoInventario>(entity =>
            {
                entity.ToTable("MovimientoInventario");
                entity.HasKey(e => e.IdMovimiento);
                entity.Property(e => e.TipoMovimiento).IsRequired().HasMaxLength(20);
                entity.Property(e => e.StockResultante).IsRequired();
                entity.Property(e => e.Motivo).IsRequired().HasMaxLength(250);
                entity.Property(e => e.Fecha).HasColumnType("datetime");
                entity.HasOne(e => e.Producto)
                    .WithMany(p => p.Movimientos)
                    .HasForeignKey(e => e.IdProducto)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Usuario)
                    .WithMany(u => u.Movimientos)
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Proveedor)
                    .WithMany(prov => prov.Movimientos)
                    .HasForeignKey(e => e.IdProveedor)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasIndex(e => e.Fecha);
            });

            modelBuilder.Entity<OrdenCompra>(entity =>
            {
                entity.ToTable("OrdenCompra");
                entity.HasKey(e => e.IdOrdenCompra);
                entity.Property(e => e.Estado).IsRequired().HasMaxLength(20);
                entity.Property(e => e.Observaciones).HasMaxLength(250);
                entity.Property(e => e.FechaCreacion).HasColumnType("datetime");
                entity.HasOne(e => e.Proveedor)
                    .WithMany(proveedor => proveedor.OrdenesCompra)
                    .HasForeignKey(e => e.IdProveedor)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Usuario)
                    .WithMany()
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.FechaCreacion);
            });

            modelBuilder.Entity<DetalleOrdenCompra>(entity =>
            {
                entity.ToTable("DetalleOrdenCompra", table =>
                {
                    table.HasCheckConstraint(
                        "CK_DetalleOrdenCompra_Cantidades",
                        "CantidadSolicitada > 0 AND CantidadRecibida >= 0 AND CantidadRecibida <= CantidadSolicitada");
                    table.HasCheckConstraint("CK_DetalleOrdenCompra_Costo", "CostoUnitario >= 0");
                });
                entity.HasKey(e => e.IdDetalleOrdenCompra);
                entity.Property(e => e.CostoUnitario).HasPrecision(12, 2);
                entity.HasOne(e => e.OrdenCompra)
                    .WithMany(orden => orden.Detalles)
                    .HasForeignKey(e => e.IdOrdenCompra)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.Producto)
                    .WithMany()
                    .HasForeignKey(e => e.IdProducto)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Configuración Bitacora
            modelBuilder.Entity<Bitacora>(entity =>
            {
                entity.ToTable("Bitacora");
                entity.HasKey(e => e.IdBitacora);
                entity.Property(e => e.TablaAfectada).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TipoOperacion).IsRequired().HasMaxLength(20);
                entity.Property(e => e.IdRegistro).IsRequired();
                entity.Property(e => e.IP).HasMaxLength(45);
                entity.Property(e => e.FechaHora).HasColumnType("datetime");
                entity.HasOne(e => e.Usuario)
                    .WithMany(u => u.Bitacoras)
                    .HasForeignKey(e => e.IdUsuario)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(e => e.FechaHora);
            });
        }
    }
}
