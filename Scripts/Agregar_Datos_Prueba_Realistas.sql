/*
    Carga idempotente de datos recientes de prueba para SIGIPP.
    Agrega ventas, recepciones, ajustes, operaciones financieras y bitacoras
    entre el 12 y el 23 de noviembre de 2026.

    Esta carga no elimina datos existentes.
*/

SET XACT_ABORT ON;
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

BEGIN TRANSACTION;

IF EXISTS (
    SELECT 1
    FROM dbo.OrdenCompra
    WHERE Observaciones = N'Datos de prueba realistas noviembre 2026'
)
BEGIN
    THROW 50001, N'Los datos de prueba realistas de noviembre 2026 ya fueron agregados.', 1;
END;

DECLARE @FechaInicio date = '2026-11-12';
DECLARE @DiaActual date = @FechaInicio;
DECLARE @DiaNumero int;
DECLARE @VentaNumero int;
DECLARE @IdProducto int;
DECLARE @StockActual int;
DECLARE @StockNuevo int;
DECLARE @Cantidad int;
DECLARE @IdMovimiento int;
DECLARE @FechaMovimiento datetime;
DECLARE @UsuarioVenta int = 1;
DECLARE @UsuarioBodega int = 2;

WHILE @DiaActual <= '2026-11-23'
BEGIN
    SET @DiaNumero = DATEDIFF(DAY, @FechaInicio, @DiaActual);

    IF DATEPART(WEEKDAY, @DiaActual) NOT IN (1, 7)
    BEGIN
        SET @VentaNumero = 1;

        WHILE @VentaNumero <= 3
        BEGIN
            SELECT @IdProducto =
                ((@DiaNumero * 7 + @VentaNumero * 11) % 45) + 1;

            SELECT @StockActual = StockActual
            FROM dbo.Producto
            WHERE IdProducto = @IdProducto;

            SET @Cantidad = 1 + ((@DiaNumero + @VentaNumero) % 4);

            IF @StockActual >= @Cantidad
            BEGIN
                SET @StockNuevo = @StockActual - @Cantidad;
                SET @FechaMovimiento =
                    DATEADD(MINUTE, 20 + (@VentaNumero * 47), CAST(@DiaActual AS datetime));

                UPDATE dbo.Producto
                SET StockActual = @StockNuevo
                WHERE IdProducto = @IdProducto;

                INSERT dbo.MovimientoInventario (
                    IdProducto, IdUsuario, IdProveedor, TipoMovimiento, Cantidad,
                    StockResultante, Motivo, Fecha
                )
                VALUES (
                    @IdProducto, @UsuarioVenta, NULL, N'Salida', @Cantidad,
                    @StockNuevo,
                    CASE @VentaNumero
                        WHEN 1 THEN N'Venta en tienda - atención de cliente'
                        WHEN 2 THEN N'Venta en tienda - producto para grooming'
                        ELSE N'Venta en tienda - pedido de mostrador'
                    END,
                    @FechaMovimiento
                );

                SET @IdMovimiento = SCOPE_IDENTITY();

                INSERT dbo.Bitacora (
                    IdUsuario, TablaAfectada, TipoOperacion, IdRegistro, IP, FechaHora
                )
                VALUES (
                    @UsuarioVenta, N'MovimientoInventario', N'INSERT',
                    @IdMovimiento, N'127.0.0.1', @FechaMovimiento
                );
            END;

            SET @VentaNumero += 1;
        END;

        IF @DiaNumero IN (0, 3, 6, 9)
        BEGIN
            DECLARE @IdProveedor int = ((@DiaNumero / 3) % 10) + 1;
            DECLARE @IdOrden int;
            DECLARE @Linea int = 1;
            DECLARE @IdProductoLinea int;
            DECLARE @CantidadLinea int;
            DECLARE @CostoLinea decimal(12,2);

            INSERT dbo.OrdenCompra (
                IdProveedor, IdUsuario, FechaCreacion, Estado, Observaciones
            )
            VALUES (
                @IdProveedor, @UsuarioBodega,
                DATEADD(MINUTE, 35, CAST(@DiaActual AS datetime)),
                N'Recibida',
                N'Datos de prueba realistas noviembre 2026'
            );

            SET @IdOrden = SCOPE_IDENTITY();

            INSERT dbo.Bitacora (
                IdUsuario, TablaAfectada, TipoOperacion, IdRegistro, IP, FechaHora
            )
            VALUES (
                @UsuarioBodega, N'OrdenCompra', N'INSERT',
                @IdOrden, N'127.0.0.1',
                DATEADD(MINUTE, 35, CAST(@DiaActual AS datetime))
            );

            WHILE @Linea <= 3
            BEGIN
                SET @IdProductoLinea =
                    ((@DiaNumero * 5 + @Linea * 13) % 45) + 1;

                SELECT
                    @CantidadLinea = CASE @Linea
                        WHEN 1 THEN 8
                        WHEN 2 THEN 6
                        ELSE 5
                    END,
                    @CostoLinea = CAST(
                        ROUND(Precio * (1 - (MargenPorcentaje / 100.0)), 2)
                        AS decimal(12,2)
                    )
                FROM dbo.Producto
                WHERE IdProducto = @IdProductoLinea;

                INSERT dbo.DetalleOrdenCompra (
                    IdOrdenCompra, IdProducto, CantidadSolicitada,
                    CantidadRecibida, CostoUnitario
                )
                VALUES (
                    @IdOrden, @IdProductoLinea, @CantidadLinea,
                    @CantidadLinea, @CostoLinea
                );

                SELECT @StockActual = StockActual
                FROM dbo.Producto
                WHERE IdProducto = @IdProductoLinea;

                SET @StockNuevo = @StockActual + @CantidadLinea;

                UPDATE dbo.Producto
                SET StockActual = @StockNuevo
                WHERE IdProducto = @IdProductoLinea;

                INSERT dbo.MovimientoInventario (
                    IdProducto, IdUsuario, IdProveedor, TipoMovimiento, Cantidad,
                    StockResultante, Motivo, Fecha
                )
                VALUES (
                    @IdProductoLinea, @UsuarioBodega, @IdProveedor,
                    N'Entrada', @CantidadLinea, @StockNuevo,
                    CONCAT(N'Recepción completa orden #', @IdOrden,
                           N'. Datos de prueba realistas.'),
                    DATEADD(MINUTE, 55 + (@Linea * 5), CAST(@DiaActual AS datetime))
                );

                SET @IdMovimiento = SCOPE_IDENTITY();

                INSERT dbo.Bitacora (
                    IdUsuario, TablaAfectada, TipoOperacion, IdRegistro, IP, FechaHora
                )
                VALUES (
                    @UsuarioBodega, N'MovimientoInventario', N'INSERT',
                    @IdMovimiento, N'127.0.0.1',
                    DATEADD(MINUTE, 55 + (@Linea * 5), CAST(@DiaActual AS datetime))
                );

                SET @Linea += 1;
            END;
        END;
    END;

    SET @DiaActual = DATEADD(DAY, 1, @DiaActual);
END;

-- Ajustes físicos auditables
DECLARE @AjusteNumero int = 1;
WHILE @AjusteNumero <= 2
BEGIN
    SET @IdProducto =
        CASE @AjusteNumero
            WHEN 1 THEN 7
            ELSE 26
        END;

    SET @FechaMovimiento =
        CASE @AjusteNumero
            WHEN 1 THEN CAST('2026-11-14 15:30:00' AS datetime)
            ELSE CAST('2026-11-20 16:15:00' AS datetime)
        END;

    SELECT @StockActual = StockActual
    FROM dbo.Producto
    WHERE IdProducto = @IdProducto;

    SET @StockNuevo = @StockActual + (CASE @AjusteNumero WHEN 1 THEN 2 ELSE -2 END);

    IF @StockNuevo >= 0
    BEGIN
        UPDATE dbo.Producto
        SET StockActual = @StockNuevo
        WHERE IdProducto = @IdProducto;

        INSERT dbo.MovimientoInventario (
            IdProducto, IdUsuario, IdProveedor, TipoMovimiento, Cantidad,
            StockResultante, Motivo, Fecha
        )
        VALUES (
            @IdProducto, @UsuarioBodega, NULL, N'Ajuste', 2,
            @StockNuevo,
            CONCAT(
                N'Conteo previo: ', @StockActual,
                N'; diferencia ', CASE WHEN @StockNuevo > @StockActual THEN N'+' ELSE N'-' END,
                N'2. Corrección de conteo físico'
            ),
            @FechaMovimiento
        );

        SET @IdMovimiento = SCOPE_IDENTITY();

        INSERT dbo.Bitacora (
            IdUsuario, TablaAfectada, TipoOperacion, IdRegistro, IP, FechaHora
        )
        VALUES (
            @UsuarioBodega, N'MovimientoInventario', N'UPDATE',
            @IdMovimiento, N'127.0.0.1', @FechaMovimiento
        );
    END;

    SET @AjusteNumero += 1;
END;

-- Operaciones financieras de ejemplo compatibles con la tabla existente
DECLARE @Operacion int = 0;
WHILE @Operacion < 12
BEGIN
    DECLARE @FechaOperacion datetime2 =
        DATEADD(DAY, @Operacion, CAST('2026-11-12 10:00:00' AS datetime2));

    IF @Operacion % 3 = 0
    BEGIN
        INSERT dbo.FinanzasOperacion (
            Tipo, Categoria, Descripcion, Monto, Fecha, IdUsuario
        )
        VALUES (
            N'Gasto', N'Operación',
            CONCAT(N'Compra de insumos de grooming - lote ', @Operacion + 1),
            CAST(85000 + (@Operacion * 7250) AS decimal(18,2)),
            @FechaOperacion, @UsuarioBodega
        );
    END;
    ELSE
    BEGIN
        INSERT dbo.FinanzasOperacion (
            Tipo, Categoria, Descripcion, Monto, Fecha, IdUsuario
        )
        VALUES (
            N'Ingreso', N'Servicios',
            CONCAT(N'Servicios de grooming y estética - semana ', (@Operacion / 3) + 1),
            CAST(175000 + (@Operacion * 12500) AS decimal(18,2)),
            @FechaOperacion, @UsuarioVenta
        );
    END;

    SET @Operacion += 1;
END;

COMMIT TRANSACTION;

SELECT
    (SELECT COUNT(*) FROM dbo.MovimientoInventario
     WHERE Motivo LIKE N'%prueba realista%'
        OR Motivo LIKE N'%Datos de prueba realistas%'
        OR Motivo LIKE N'%atención de cliente%'
        OR Motivo LIKE N'%pedido de mostrador%'
        OR Motivo LIKE N'%producto para grooming%'
        OR Motivo LIKE N'%Corrección de conteo físico%') AS MovimientosAgregados,
    (SELECT COUNT(*) FROM dbo.OrdenCompra
     WHERE Observaciones = N'Datos de prueba realistas noviembre 2026') AS OrdenesAgregadas,
    (SELECT COUNT(*) FROM dbo.FinanzasOperacion
     WHERE Descripcion LIKE N'%lote %'
        OR Descripcion LIKE N'Servicios de grooming y estética%') AS OperacionesFinancierasAgregadas,
    (SELECT COUNT(*) FROM dbo.Bitacora
     WHERE FechaHora >= '2026-11-12' AND FechaHora < '2026-11-24') AS BitacorasRecientes;
