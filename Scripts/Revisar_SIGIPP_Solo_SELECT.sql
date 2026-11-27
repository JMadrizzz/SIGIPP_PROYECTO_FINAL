/*
    Revisión de solo lectura para SIGIPP.
    Seleccione SIGIPP como base activa antes de ejecutar.
    Si la columna MargenPorcentaje aún no existe, ejecute aparte Finanzas_MargenEditable.sql primero.
    Este archivo contiene únicamente consultas SELECT.
*/

SELECT DB_NAME() AS BaseSeleccionada;

SELECT
    s.name AS Esquema,
    t.name AS Tabla,
    SUM(p.rows) AS CantidadFilas
FROM sys.tables AS t
JOIN sys.schemas AS s ON s.schema_id = t.schema_id
JOIN sys.partitions AS p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE t.is_ms_shipped = 0
GROUP BY s.name, t.name
ORDER BY s.name, t.name;

SELECT
    c.TABLE_SCHEMA AS Esquema,
    c.TABLE_NAME AS Tabla,
    c.ORDINAL_POSITION AS Posicion,
    c.COLUMN_NAME AS Columna,
    c.DATA_TYPE AS Tipo,
    c.IS_NULLABLE AS AceptaNulos,
    cc.definition AS ExpresionCalculada
FROM INFORMATION_SCHEMA.COLUMNS AS c
LEFT JOIN sys.computed_columns AS cc
    ON cc.object_id = OBJECT_ID(QUOTENAME(c.TABLE_SCHEMA) + N'.' + QUOTENAME(c.TABLE_NAME))
    AND cc.name = c.COLUMN_NAME
WHERE c.TABLE_SCHEMA = N'dbo'
ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION;

SELECT
    IdProducto,
    SKU,
    Nombre,
    IdCategoria,
    Precio AS PrecioVenta,
    MargenPorcentaje,
    CostoUnitario,
    CAST(ROUND(Precio * (1 - (MargenPorcentaje / 100.0)), 2) AS DECIMAL(12, 2)) AS CostoEsperado,
    CAST(Precio - CostoUnitario AS DECIMAL(12, 2)) AS GananciaUnitaria,
    CAST(CASE WHEN Precio > 0 THEN (Precio - CostoUnitario) * 100.0 / Precio ELSE 0 END AS DECIMAL(6, 2)) AS MargenRealCalculado,
    CASE
        WHEN CostoUnitario = CAST(ROUND(Precio * (1 - (MargenPorcentaje / 100.0)), 2) AS DECIMAL(12, 2)) THEN N'Correcto'
        ELSE N'Revisar'
    END AS EstadoCalculo,
    StockActual,
    StockMinimo,
    Estado
FROM dbo.Producto
ORDER BY Nombre;

SELECT
    IdMovimiento,
    Fecha,
    TipoMovimiento,
    SKU,
    Producto,
    Cantidad,
    Motivo,
    StockResultante,
    PrecioVentaActual,
    CostoUnitarioActual,
    CASE
        WHEN TipoMovimiento = 'Salida' AND Motivo LIKE '%venta%'
            THEN CAST(PrecioVentaActual * Cantidad AS DECIMAL(12, 2))
        ELSE CAST(0 AS DECIMAL(12, 2))
    END AS VentaEstimadaAlPrecioActual
FROM (
    SELECT
        m.IdMovimiento,
        m.Fecha,
        m.TipoMovimiento,
        p.SKU,
        p.Nombre AS Producto,
        m.Cantidad,
        m.Motivo,
        m.StockResultante,
        p.Precio AS PrecioVentaActual,
        p.CostoUnitario AS CostoUnitarioActual
    FROM dbo.MovimientoInventario AS m
    LEFT JOIN dbo.Producto AS p ON p.IdProducto = m.IdProducto
) AS Movimientos
ORDER BY Fecha DESC, IdMovimiento DESC;

SELECT IdCategoria, Nombre, Estado
FROM dbo.Categoria
ORDER BY Nombre;

SELECT IdProveedor, Nombre, Telefono, Email, Estado
FROM dbo.Proveedor
ORDER BY Nombre;

SELECT
    r.IdRol,
    r.NombreRol,
    r.Descripcion,
    COUNT(u.IdUsuario) AS UsuariosAsignados
FROM dbo.Rol AS r
LEFT JOIN dbo.Usuario AS u ON u.IdRol = r.IdRol
GROUP BY r.IdRol, r.NombreRol, r.Descripcion
ORDER BY r.NombreRol;

SELECT
    u.IdUsuario,
    u.Nombre,
    r.NombreRol AS Rol,
    u.Estado
FROM dbo.Usuario AS u
LEFT JOIN dbo.Rol AS r ON r.IdRol = u.IdRol
ORDER BY u.Nombre;

SELECT IdPermiso, Codigo, Nombre, Descripcion
FROM dbo.Permiso
ORDER BY Codigo;

SELECT
    r.NombreRol,
    p.Codigo AS CodigoPermiso,
    p.Nombre AS Permiso
FROM dbo.RolPermiso AS rp
JOIN dbo.Rol AS r ON r.IdRol = rp.IdRol
JOIN dbo.Permiso AS p ON p.IdPermiso = rp.IdPermiso
ORDER BY r.NombreRol, p.Codigo;

SELECT IdBitacora, IdUsuario, TablaAfectada, TipoOperacion, IdRegistro, IP, FechaHora
FROM dbo.Bitacora
ORDER BY FechaHora DESC, IdBitacora DESC;

SELECT IdFinanzas, IdProducto, Costo, PorcentajeVenta, Ganancia, MargenGanancia
FROM dbo.FinanzasProducto
ORDER BY IdFinanzas;

SELECT IdFinanzasOperacion, Tipo, Categoria, Descripcion, Monto, Fecha, IdUsuario
FROM dbo.FinanzasOperacion
ORDER BY Fecha DESC, IdFinanzasOperacion DESC;
