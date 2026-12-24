/* =====================================================================================
   SIAP · Script 19 · Prorrateo del recurso de una cancelación de ministración
                      y número de solicitud reutilizable cuando la adecuación se canceló
   - adecuacion_prorrateo_cancelacion: en un traspaso compensado con cancelación, cuánto recibe
     cada clave (movimiento) de cada renglón de la cancelación (ministración, clave y mes de origen).
     Es el control para las ministraciones virtuales (MV).
   - Si existe un índice o restricción ÚNICA sobre adecuaciones.NumSolicitud, se cambia por uno que
     no cuente las adecuaciones canceladas (EstatusId 4): así la adecuación correcta puede usar el
     mismo número de solicitud de la que se canceló (también si la regla ya tenía filtro sin EstatusId).
   SQL Server 2012 o superior. Se puede ejecutar más de una vez. Ejecutar después del 17 y el 18.
   ===================================================================================== */
USE [SIAP_DB];
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.cancelacion_ministracion_det', N'U') IS NULL
BEGIN
    RAISERROR(N'Falta ejecutar antes el script 17 (cancelaciones de ministración). No se hizo ningún cambio.', 16, 1);
    SET NOEXEC ON;   -- no ejecuta el resto del script
END
GO

-- 1. Prorrateo --------------------------------------------------------------------------
IF OBJECT_ID(N'dbo.adecuacion_prorrateo_cancelacion', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.adecuacion_prorrateo_cancelacion
    (
        Id                INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_adecuacion_prorrateo_cancelacion PRIMARY KEY,
        AdecuacionId      INT            NOT NULL,
        Secuencia         INT            NOT NULL,      -- movimiento que recibe (adecuacionmovimientos.Secuencia)
        ClaveRecibe       NVARCHAR(100)   NULL,
        CancelacionDetId  INT            NOT NULL,      -- renglón de la cancelación (origen)
        MinistracionId    INT            NULL,          -- ministración de origen
        Folio             NVARCHAR(30)   NULL,          -- folio de la ministración de origen
        ClaveOrigen       NVARCHAR(100)   NULL,
        MesOrigen         TINYINT        NOT NULL,      -- mes de la ministración que se canceló
        Importe           DECIMAL(18,2)  NOT NULL,
        FechaRegistro     DATETIME2(0)   NOT NULL CONSTRAINT DF_adecuacion_prorrateo_Fecha DEFAULT (SYSDATETIME()),
        CONSTRAINT FK_prorrateo_adecuacion FOREIGN KEY (AdecuacionId) REFERENCES dbo.adecuaciones (Id) ON DELETE CASCADE,
        CONSTRAINT FK_prorrateo_cancelacion_det FOREIGN KEY (CancelacionDetId) REFERENCES dbo.cancelacion_ministracion_det (Id),
        CONSTRAINT CK_prorrateo_importe CHECK (Importe > 0)
    );
    CREATE INDEX IX_prorrateo_adecuacion ON dbo.adecuacion_prorrateo_cancelacion (AdecuacionId, Secuencia);
    CREATE INDEX IX_prorrateo_ministracion ON dbo.adecuacion_prorrateo_cancelacion (MinistracionId) INCLUDE (Importe, MesOrigen);
    PRINT N'Tabla adecuacion_prorrateo_cancelacion creada';
END
GO

-- 2. Número de solicitud: las canceladas no lo ocupan -------------------------------------
-- Busca reglas ÚNICAS de adecuaciones que incluyan NumSolicitud y que todavía cuenten las canceladas
-- (sin filtro, o con un filtro que no menciona EstatusId; p. ej. UX_adecuaciones_Ejercicio_Solicitud
-- con filtro "Ejercicio IS NOT NULL AND NumSolicitud IS NOT NULL"). Las cambia por una que excluye EstatusId 4.
DECLARE @sql NVARCHAR(MAX) = N'', @hay INT = 0;
DECLARE @reglas TABLE (Nombre SYSNAME, EsRestriccion BIT);
INSERT INTO @reglas (Nombre, EsRestriccion)
SELECT i.name, i.is_unique_constraint
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.adecuaciones') AND i.is_unique = 1 AND i.is_primary_key = 0
  AND (i.has_filter = 0 OR i.filter_definition NOT LIKE N'%EstatusId%')
  AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND c.name = N'NumSolicitud');
SELECT @hay = COUNT(*) FROM @reglas;
SELECT @sql = @sql + CASE WHEN EsRestriccion = 1
                          THEN N'ALTER TABLE dbo.adecuaciones DROP CONSTRAINT ' + QUOTENAME(Nombre) + N'; '
                          ELSE N'DROP INDEX ' + QUOTENAME(Nombre) + N' ON dbo.adecuaciones; ' END
FROM @reglas;
IF @hay > 0
BEGIN
    IF EXISTS (SELECT Ejercicio, NumSolicitud FROM dbo.adecuaciones
               WHERE Ejercicio IS NOT NULL AND NumSolicitud IS NOT NULL AND EstatusId <> 4
               GROUP BY Ejercicio, NumSolicitud HAVING COUNT(*) > 1)
        PRINT N'Hay números de solicitud repetidos entre adecuaciones activas: no se cambia la regla. Revise esas adecuaciones.';
    ELSE
    BEGIN
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        EXEC sp_executesql @sql;
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.adecuaciones') AND name = N'UX_adecuaciones_Ejercicio_Solicitud')
            EXEC (N'CREATE UNIQUE INDEX UX_adecuaciones_Ejercicio_Solicitud ON dbo.adecuaciones (Ejercicio, NumSolicitud)
                   WHERE Ejercicio IS NOT NULL AND NumSolicitud IS NOT NULL AND EstatusId <> 4;');
        ELSE
            EXEC (N'CREATE UNIQUE INDEX UX_adecuaciones_solicitud_activa ON dbo.adecuaciones (Ejercicio, NumSolicitud)
                   WHERE Ejercicio IS NOT NULL AND NumSolicitud IS NOT NULL AND EstatusId <> 4;');
        COMMIT TRANSACTION;
        PRINT N'Regla de número de solicitud cambiada: ya no cuenta las adecuaciones canceladas (EstatusId 4).';
    END
END
ELSE PRINT N'La regla del número de solicitud ya no cuenta las canceladas (o no existe): no hay nada que cambiar.';
GO

-- 3. Revisión ------------------------------------------------------------------------------
SELECT CASE WHEN OBJECT_ID(N'dbo.adecuacion_prorrateo_cancelacion', N'U') IS NULL THEN N'FALTA' ELSE N'OK' END AS TablaProrrateo,
       (SELECT COUNT(*) FROM sys.indexes i
        WHERE i.object_id = OBJECT_ID(N'dbo.adecuaciones') AND i.is_unique = 1 AND i.is_primary_key = 0
          AND (i.has_filter = 0 OR i.filter_definition NOT LIKE N'%EstatusId%')
          AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                      WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND c.name = N'NumSolicitud')) AS ReglasUnicasQueBloquean;
SELECT i.name AS Regla, i.filter_definition AS Filtro FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.adecuaciones') AND i.is_unique = 1 AND i.is_primary_key = 0;
GO
SET NOEXEC OFF;
GO
