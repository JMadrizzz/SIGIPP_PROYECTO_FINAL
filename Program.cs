using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using SIGIPP.Data;
using SIGIPP.Models;
using SIGIPP.Services;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// BASE DE DATOS
// ==========================================

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddSingleton<SigippDatabaseSessionInterceptor>();
builder.Services.AddDbContext<SIGIPPContext>((services, options) =>
    options.UseSqlServer(connectionString)
        .AddInterceptors(services.GetRequiredService<SigippDatabaseSessionInterceptor>())
);

// ==========================================
// AUTENTICACIÓN
// ==========================================

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.LoginPath = "/login.html";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsJsonAsync(new { message = "Su sesión expiró. Inicie sesión nuevamente." });
            }

            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                return context.Response.WriteAsJsonAsync(new { message = "No está autorizado para realizar esta acción." });
            }

            context.Response.Redirect("/Dashboard");
            return Task.CompletedTask;
        };
    });

var policyPermissions = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["DashboardConsulta"] = PermissionCodes.DashboardView,
    ["InventarioLectura"] = PermissionCodes.ProductsView,
    ["ProductosGestion"] = PermissionCodes.ProductsManage,
    ["MovimientosConsulta"] = PermissionCodes.MovementsView,
    ["RegistrarEntrada"] = PermissionCodes.InventoryEntry,
    ["RegistrarSalida"] = PermissionCodes.InventoryExit,
    ["InventarioAjuste"] = PermissionCodes.InventoryAdjust,
    ["ComprasGestion"] = PermissionCodes.PurchasesManage,
    ["ProveedoresConsulta"] = PermissionCodes.SuppliersView,
    ["BitacoraConsulta"] = PermissionCodes.AuditView,
    ["UsuariosGestion"] = PermissionCodes.UsersManage,
    ["RolesGestion"] = PermissionCodes.RolesManage,
    ["FinanzasConsulta"] = PermissionCodes.FinanceView,
    ["FinanzasGestionMargenes"] = PermissionCodes.FinanceManageMargins
};

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Administrador", policy => policy.AddRequirements(new PermissionRequirement(PermissionCodes.RolesManage)));
    foreach (var (policyName, permissionCode) in policyPermissions)
        options.AddPolicy(policyName, policy => policy.AddRequirements(new PermissionRequirement(permissionCode)));
});

// ==========================================
// SERVICIOS
// ==========================================

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProductoService, ProductoService>();
builder.Services.AddScoped<IAuthorizationHandler, RolePermissionAuthorizationHandler>();

builder.Services.AddControllers();
builder.Services.AddRazorPages();

var app = builder.Build();

// ==========================================
// BASE DE DATOS
// ==========================================

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<SIGIPPContext>();

    context.Database.EnsureCreated();
    context.Database.ExecuteSqlRaw("""
        IF OBJECT_ID(N'dbo.Permiso', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.Permiso (
                IdPermiso int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Permiso PRIMARY KEY,
                Codigo nvarchar(60) NOT NULL,
                Nombre nvarchar(100) NOT NULL,
                Descripcion nvarchar(250) NULL
            );
            CREATE UNIQUE INDEX IX_Permiso_Codigo ON dbo.Permiso(Codigo);
        END;
        IF OBJECT_ID(N'dbo.RolPermiso', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.RolPermiso (
                IdRol int NOT NULL,
                IdPermiso int NOT NULL,
                CONSTRAINT PK_RolPermiso PRIMARY KEY (IdRol, IdPermiso),
                CONSTRAINT FK_RolPermiso_Rol FOREIGN KEY (IdRol) REFERENCES dbo.Rol(IdRol) ON DELETE CASCADE,
                CONSTRAINT FK_RolPermiso_Permiso FOREIGN KEY (IdPermiso) REFERENCES dbo.Permiso(IdPermiso) ON DELETE CASCADE
            );
        END;
        IF OBJECT_ID(N'dbo.OrdenCompra', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.OrdenCompra (
                IdOrdenCompra int IDENTITY(1,1) NOT NULL CONSTRAINT PK_OrdenCompra PRIMARY KEY,
                IdProveedor int NOT NULL,
                IdUsuario int NOT NULL,
                FechaCreacion datetime NOT NULL,
                Estado nvarchar(20) NOT NULL,
                Observaciones nvarchar(250) NULL,
                CONSTRAINT FK_OrdenCompra_Proveedor FOREIGN KEY (IdProveedor) REFERENCES dbo.Proveedor(IdProveedor),
                CONSTRAINT FK_OrdenCompra_Usuario FOREIGN KEY (IdUsuario) REFERENCES dbo.Usuario(IdUsuario)
            );
            CREATE INDEX IX_OrdenCompra_FechaCreacion ON dbo.OrdenCompra(FechaCreacion);
        END;
        IF OBJECT_ID(N'dbo.DetalleOrdenCompra', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.DetalleOrdenCompra (
                IdDetalleOrdenCompra int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DetalleOrdenCompra PRIMARY KEY,
                IdOrdenCompra int NOT NULL,
                IdProducto int NOT NULL,
                CantidadSolicitada int NOT NULL,
                CantidadRecibida int NOT NULL CONSTRAINT DF_DetalleOrdenCompra_CantidadRecibida DEFAULT 0,
                CostoUnitario decimal(12,2) NOT NULL,
                CONSTRAINT FK_DetalleOrdenCompra_OrdenCompra FOREIGN KEY (IdOrdenCompra) REFERENCES dbo.OrdenCompra(IdOrdenCompra) ON DELETE CASCADE,
                CONSTRAINT FK_DetalleOrdenCompra_Producto FOREIGN KEY (IdProducto) REFERENCES dbo.Producto(IdProducto),
                CONSTRAINT CK_DetalleOrdenCompra_Cantidades CHECK (CantidadSolicitada > 0 AND CantidadRecibida >= 0 AND CantidadRecibida <= CantidadSolicitada),
                CONSTRAINT CK_DetalleOrdenCompra_Costo CHECK (CostoUnitario >= 0)
            );
            CREATE INDEX IX_DetalleOrdenCompra_OrdenCompra ON dbo.DetalleOrdenCompra(IdOrdenCompra);
        END;
        """);
    var roleDescriptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Administrador"] = "Acceso total al sistema, gestión de usuarios, configuración y bitácora.",
        ["Encargado de Bodega"] = "Gestiona productos, entradas, salidas, ajustes y existencias.",
        ["Vendedor / Cajero"] = "Consulta existencias y registra salidas por ventas o servicios.",
        ["CEO / Patrocinador"] = "Consulta dashboard, indicadores y reportes estratégicos.",
        ["Supervisor de Inventario"] = "Supervisa existencias, movimientos y niveles mínimos de inventario.",
        ["Groomer"] = "Consulta y registra consumo de productos utilizados en servicios de grooming.",
        ["Compras"] = "Gestiona necesidades de abastecimiento y relación con proveedores.",
        ["Auditor"] = "Consulta movimientos y registros de auditoría del sistema.",
        ["Asistente de Bodega"] = "Apoya en recepción, almacenamiento y control físico de productos.",
        ["Consulta"] = "Acceso únicamente de lectura a información autorizada del inventario."
    };

    var existingRoles = context.Roles.ToDictionary(role => role.NombreRol, StringComparer.Ordinal);
    foreach (var (name, description) in roleDescriptions)
    {
        if (existingRoles.TryGetValue(name, out var existingRole))
        {
            if (string.IsNullOrWhiteSpace(existingRole.Descripcion))
                existingRole.Descripcion = description;
        }
        else
        {
            context.Roles.Add(new Rol { NombreRol = name, Descripcion = description });
        }
    }

    if (existingRoles.TryGetValue("CEO", out var legacyCeoRole) &&
        string.IsNullOrWhiteSpace(legacyCeoRole.Descripcion))
        legacyCeoRole.Descripcion = roleDescriptions["CEO / Patrocinador"];

    context.SaveChanges();

    var existingPermissions = context.Permisos.ToDictionary(permission => permission.Codigo, StringComparer.Ordinal);
    var newPermissionCodes = new HashSet<string>(StringComparer.Ordinal);
    foreach (var definition in PermissionCatalog.All)
    {
        if (existingPermissions.TryGetValue(definition.Code, out var existingPermission))
        {
            existingPermission.Nombre = definition.Name;
            existingPermission.Descripcion = definition.Description;
        }
        else
        {
            context.Permisos.Add(new Permiso
            {
                Codigo = definition.Code,
                Nombre = definition.Name,
                Descripcion = definition.Description
            });
            newPermissionCodes.Add(definition.Code);
        }
    }
    context.SaveChanges();

    if (!context.RolesPermisos.Any())
    {
        var permissionsByCode = context.Permisos.ToDictionary(permission => permission.Codigo, StringComparer.Ordinal);
        foreach (var role in context.Roles)
        {
            if (!PermissionCatalog.DefaultByRole.TryGetValue(role.NombreRol, out var defaults))
                continue;

            foreach (var permissionCode in defaults)
                context.RolesPermisos.Add(new RolPermiso
                {
                    IdRol = role.IdRol,
                    IdPermiso = permissionsByCode[permissionCode].IdPermiso
                });
        }
        context.SaveChanges();
    }

    if (newPermissionCodes.Count > 0)
    {
        var rolesByName = context.Roles.ToDictionary(role => role.NombreRol, StringComparer.Ordinal);
        var permissionsByCode = context.Permisos.ToDictionary(permission => permission.Codigo, StringComparer.Ordinal);
        foreach (var (roleName, defaultPermissionCodes) in PermissionCatalog.DefaultByRole)
        {
            if (!rolesByName.TryGetValue(roleName, out var role))
                continue;

            foreach (var permissionCode in defaultPermissionCodes.Where(newPermissionCodes.Contains))
            {
                var permissionId = permissionsByCode[permissionCode].IdPermiso;
                if (!context.RolesPermisos.Any(grant =>
                        grant.IdRol == role.IdRol && grant.IdPermiso == permissionId))
                    context.RolesPermisos.Add(new RolPermiso
                    {
                        IdRol = role.IdRol,
                        IdPermiso = permissionId
                    });
            }
        }
        context.SaveChanges();
    }

    var administratorRole = context.Roles.First(role => role.NombreRol == "Administrador");
    var assignedAdministratorPermissions = context.RolesPermisos
        .Where(grant => grant.IdRol == administratorRole.IdRol)
        .Select(grant => grant.IdPermiso)
        .ToHashSet();
    foreach (var permission in context.Permisos)
    {
        if (!assignedAdministratorPermissions.Contains(permission.IdPermiso))
            context.RolesPermisos.Add(new RolPermiso
            {
                IdRol = administratorRole.IdRol,
                IdPermiso = permission.IdPermiso
            });
    }
    context.SaveChanges();
}

// ==========================================
// MIDDLEWARE
// ==========================================

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("VERCEL")))
    app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();

app.UseAuthorization();

// ==========================================
// CONTROLADORES
// ==========================================

app.MapControllers();

app.MapRazorPages();

// ==========================================
// PÁGINA PRINCIPAL
// ==========================================

app.MapGet("/", () => Results.Redirect("/login.html"));
app.MapGet("/Dashboard", () => Results.Redirect("/dashboard_FUNCIONAL.html"));
app.MapGet("/Error", () => Results.Problem(
    title: "Ocurrió un error inesperado.",
    statusCode: StatusCodes.Status500InternalServerError));

app.Run();

internal sealed class SigippDatabaseSessionInterceptor : DbConnectionInterceptor
{
    private const string RequiredSessionOptions = """
        SET ANSI_NULLS ON;
        SET QUOTED_IDENTIFIER ON;
        SET ANSI_PADDING ON;
        SET ANSI_WARNINGS ON;
        SET ARITHABORT ON;
        SET CONCAT_NULL_YIELDS_NULL ON;
        SET NUMERIC_ROUNDABORT OFF;
        """;

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = connection.CreateCommand();
        command.CommandText = RequiredSessionOptions;
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = RequiredSessionOptions;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
