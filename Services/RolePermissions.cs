using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;

namespace SIGIPP.Services
{
    public static class PermissionCodes
    {
        public const string DashboardView = "Dashboard.View";
        public const string ProductsView = "Products.View";
        public const string ProductsManage = "Products.Manage";
        public const string MovementsView = "Movements.View";
        public const string InventoryEntry = "Inventory.Entry";
        public const string InventoryExit = "Inventory.Exit";
        public const string InventoryAdjust = "Inventory.Adjust";
        public const string PurchasesManage = "Inventory.PurchasesManage";
        public const string SuppliersView = "Suppliers.View";
        public const string UsersManage = "Users.Manage";
        public const string RolesManage = "Roles.Manage";
        public const string AuditView = "Audit.View";
        public const string FinanceView = "Finance.View";
        public const string FinanceManageMargins = "Finance.ManageMargins";
    }

    public sealed record PermissionDefinition(string Code, string Name, string Description);

    public static class PermissionCatalog
    {
        public static IReadOnlyList<PermissionDefinition> All { get; } =
        [
            new(PermissionCodes.DashboardView, "Consultar dashboard", "Consultar indicadores y resumen ejecutivo."),
            new(PermissionCodes.ProductsView, "Consultar productos", "Consultar el catálogo y existencias."),
            new(PermissionCodes.ProductsManage, "Gestionar productos", "Crear y modificar productos del catálogo."),
            new(PermissionCodes.MovementsView, "Consultar movimientos", "Consultar el historial de entradas y salidas."),
            new(PermissionCodes.InventoryEntry, "Registrar entradas", "Registrar recepción de productos al inventario."),
            new(PermissionCodes.InventoryExit, "Registrar salidas", "Registrar consumo o venta de productos."),
            new(PermissionCodes.InventoryAdjust, "Ajustar existencias", "Registrar conteos físicos y ajustes auditables de stock."),
            new(PermissionCodes.PurchasesManage, "Gestionar compras y proveedores", "Administrar proveedores, solicitudes y recepciones de compra."),
            new(PermissionCodes.SuppliersView, "Consultar proveedores", "Consultar proveedores disponibles para abastecimiento."),
            new(PermissionCodes.UsersManage, "Gestionar usuarios", "Crear, modificar, activar y bloquear usuarios."),
            new(PermissionCodes.RolesManage, "Gestionar roles", "Crear roles y asignar sus permisos."),
            new(PermissionCodes.AuditView, "Consultar bitácora", "Consultar y exportar registros de auditoría."),
            new(PermissionCodes.FinanceView, "Consultar finanzas", "Consultar rentabilidad estimada del catálogo y movimientos de venta."),
            new(PermissionCodes.FinanceManageMargins, "Modificar márgenes de rentabilidad", "Editar y guardar el margen porcentual de cada producto.")
        ];

        public static IReadOnlyDictionary<string, string[]> DefaultByRole { get; } =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["Administrador"] = All.Select(permission => permission.Code).ToArray(),
                ["Encargado de Bodega"] =
                [
                    PermissionCodes.ProductsView, PermissionCodes.ProductsManage, PermissionCodes.MovementsView,
                    PermissionCodes.InventoryEntry, PermissionCodes.InventoryExit, PermissionCodes.SuppliersView,
                    PermissionCodes.FinanceView, PermissionCodes.InventoryAdjust, PermissionCodes.PurchasesManage
                ],
                ["Vendedor / Cajero"] =
                [
                    PermissionCodes.ProductsView, PermissionCodes.MovementsView, PermissionCodes.InventoryExit,
                    PermissionCodes.FinanceView
                ],
                ["CEO / Patrocinador"] = [PermissionCodes.DashboardView, PermissionCodes.FinanceView],
                ["CEO"] = [PermissionCodes.DashboardView, PermissionCodes.FinanceView],
                ["Supervisor de Inventario"] =
                [
                    PermissionCodes.DashboardView, PermissionCodes.ProductsView, PermissionCodes.MovementsView,
                    PermissionCodes.FinanceView, PermissionCodes.InventoryAdjust
                ],
                ["Groomer"] =
                [
                    PermissionCodes.ProductsView, PermissionCodes.MovementsView, PermissionCodes.InventoryExit
                ],
                ["Compras"] =
                [
                    PermissionCodes.ProductsView, PermissionCodes.MovementsView, PermissionCodes.InventoryEntry,
                    PermissionCodes.SuppliersView, PermissionCodes.FinanceView, PermissionCodes.PurchasesManage
                ],
                ["Auditor"] =
                [
                    PermissionCodes.ProductsView, PermissionCodes.MovementsView, PermissionCodes.AuditView,
                    PermissionCodes.FinanceView
                ],
                ["Asistente de Bodega"] =
                [
                    PermissionCodes.ProductsView, PermissionCodes.MovementsView, PermissionCodes.InventoryEntry,
                    PermissionCodes.SuppliersView
                ],
                ["Consulta"] = [PermissionCodes.ProductsView, PermissionCodes.MovementsView]
            };
    }

    public sealed class PermissionRequirement(string permissionCode) : IAuthorizationRequirement
    {
        public string PermissionCode { get; } = permissionCode;
    }

    public sealed class RolePermissionAuthorizationHandler(SIGIPPContext context)
        : AuthorizationHandler<PermissionRequirement>
    {
        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext contextAuthorization,
            PermissionRequirement requirement)
        {
            var userIdClaim = contextAuthorization.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(userIdClaim, out var userId))
                return;

            var roleId = await context.Usuarios
                .AsNoTracking()
                .Where(user => user.IdUsuario == userId && user.Estado == 1)
                .Select(user => (int?)user.IdRol)
                .FirstOrDefaultAsync();
            if (roleId == null)
                return;

            var hasPermission = await context.RolesPermisos
                .AsNoTracking()
                .AnyAsync(grant =>
                    grant.IdRol == roleId.Value &&
                    grant.Permiso != null &&
                    grant.Permiso.Codigo == requirement.PermissionCode);

            if (hasPermission)
                contextAuthorization.Succeed(requirement);
        }
    }
}
