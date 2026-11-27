SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;

BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH(N'dbo.Producto', N'MargenPorcentaje') IS NULL
    BEGIN
        ALTER TABLE dbo.Producto
        ADD MargenPorcentaje DECIMAL(5,2) NOT NULL
            CONSTRAINT DF_Producto_MargenPorcentaje DEFAULT (45.00) WITH VALUES;
    END;

    IF EXISTS (
        SELECT 1
        FROM sys.computed_columns
        WHERE object_id = OBJECT_ID(N'dbo.Producto')
          AND name = N'CostoUnitario'
          AND definition NOT LIKE N'%MargenPorcentaje%'
    )
    BEGIN
        ALTER TABLE dbo.Producto DROP COLUMN CostoUnitario;
    END;

    IF COL_LENGTH(N'dbo.Producto', N'CostoUnitario') IS NULL
    BEGIN
        ALTER TABLE dbo.Producto
        ADD CostoUnitario AS
            CAST(ROUND(Precio * (1 - (MargenPorcentaje / 100.0)), 2) AS DECIMAL(12,2)) PERSISTED;
    END;

    IF NOT EXISTS (
        SELECT 1
        FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.Producto')
          AND name = N'CK_Producto_MargenPorcentaje_Range'
    )
    BEGIN
        EXEC(N'
            ALTER TABLE dbo.Producto WITH CHECK
            ADD CONSTRAINT CK_Producto_MargenPorcentaje_Range
                CHECK (MargenPorcentaje >= 0 AND MargenPorcentaje <= 100);
        ');
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
