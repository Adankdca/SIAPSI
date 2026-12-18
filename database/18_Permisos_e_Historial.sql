/* =====================================================================================
   SIAP · Script 18 · Permisos de cancelaciones y facultad para cancelar adecuaciones,
                      historial de movimientos por documento
   - usuarios_accesos.VerCancelaciones     : módulo "Cancelaciones de ministración"
                                              (se inicia igual que VerMinistraciones)
   - usuarios_accesos.CancelarAdecuaciones : cancelar adecuaciones en trámite o registradas
                                              (el Administrador siempre puede)
   - bitacora_logs.Entidad / EntidadId / Documento / Ip : cada movimiento queda ligado a su
     documento (ADECUACION, MINISTRACION, CANCELACION) para mostrar su historial.
     Se ligan también los movimientos anteriores que traen "Id N" en el detalle.
   SQL Server 2012 o superior. Se puede ejecutar más de una vez.
   ===================================================================================== */
USE [SIAP_DB];
GO
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'dbo.usuarios_accesos', N'U') IS NULL OR OBJECT_ID(N'dbo.bitacora_logs', N'U') IS NULL
    RAISERROR(N'No existen usuarios_accesos o bitacora_logs: revise la base de datos.', 16, 1);
GO

-- 1. Permisos ---------------------------------------------------------------------------
IF COL_LENGTH(N'dbo.usuarios_accesos', N'VerCancelaciones') IS NULL
BEGIN
    ALTER TABLE dbo.usuarios_accesos ADD VerCancelaciones BIT NOT NULL CONSTRAINT DF_usuarios_accesos_VerCancelaciones DEFAULT (0);
    PRINT N'usuarios_accesos.VerCancelaciones agregado';
END
GO
-- Quien ya veía ministraciones sigue viendo las cancelaciones (se puede quitar en Usuarios)
IF NOT EXISTS (SELECT 1 FROM dbo.usuarios_accesos WHERE VerCancelaciones = 1)
    UPDATE dbo.usuarios_accesos SET VerCancelaciones = ISNULL(VerMinistraciones, 0);
GO
IF COL_LENGTH(N'dbo.usuarios_accesos', N'CancelarAdecuaciones') IS NULL
BEGIN
    ALTER TABLE dbo.usuarios_accesos ADD CancelarAdecuaciones BIT NOT NULL CONSTRAINT DF_usuarios_accesos_CancelarAdecuaciones DEFAULT (0);
    PRINT N'usuarios_accesos.CancelarAdecuaciones agregado';
END
GO

-- 2. Historial por documento ------------------------------------------------------------
IF COL_LENGTH(N'dbo.bitacora_logs', N'Entidad') IS NULL
    ALTER TABLE dbo.bitacora_logs ADD Entidad NVARCHAR(30) NULL;
IF COL_LENGTH(N'dbo.bitacora_logs', N'EntidadId') IS NULL
    ALTER TABLE dbo.bitacora_logs ADD EntidadId INT NULL;
IF COL_LENGTH(N'dbo.bitacora_logs', N'Documento') IS NULL
    ALTER TABLE dbo.bitacora_logs ADD Documento NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.bitacora_logs', N'Ip') IS NULL
    ALTER TABLE dbo.bitacora_logs ADD Ip NVARCHAR(50) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_bitacora_logs_Entidad' AND object_id = OBJECT_ID(N'dbo.bitacora_logs'))
    CREATE INDEX IX_bitacora_logs_Entidad ON dbo.bitacora_logs (Entidad, EntidadId, Fecha);
GO

-- 3. Liga los movimientos anteriores que traen "Id N" en el detalle -----------------------
;WITH b AS (
    SELECT l.Id,
           CASE l.Modulo WHEN N'Adecuaciones' THEN N'ADECUACION' WHEN N'Ministraciones' THEN N'MINISTRACION' WHEN N'Cancelaciones' THEN N'CANCELACION' END AS Entidad,
           SUBSTRING(l.Detalle, PATINDEX(N'%Id [0-9]%', l.Detalle COLLATE Latin1_General_CS_AS) + 3, 12) AS Resto
    FROM dbo.bitacora_logs l
    WHERE l.EntidadId IS NULL
      AND l.Modulo IN (N'Adecuaciones', N'Ministraciones', N'Cancelaciones')
      AND l.Accion NOT IN (N'GuardarOficio', N'SubirCaratula', N'ExcelReporte', N'LeerPdf', N'Excel', N'LeerPdfCancelacion')
      AND PATINDEX(N'%Id [0-9]%', l.Detalle COLLATE Latin1_General_CS_AS) > 0
)
UPDATE l SET Entidad = b.Entidad,
             EntidadId = CAST(LEFT(b.Resto, PATINDEX(N'%[^0-9]%', b.Resto + N'x') - 1) AS INT)
FROM dbo.bitacora_logs l
JOIN b ON b.Id = l.Id
WHERE PATINDEX(N'%[^0-9]%', b.Resto + N'x') BETWEEN 2 AND 10;
PRINT CAST(@@ROWCOUNT AS NVARCHAR(20)) + N' movimientos anteriores ligados a su documento';
GO

-- 4. Revisión ------------------------------------------------------------------------------
SELECT N'usuarios_accesos' AS Tabla,
       CASE WHEN COL_LENGTH(N'dbo.usuarios_accesos', N'VerCancelaciones') IS NULL THEN N'FALTA' ELSE N'OK' END AS VerCancelaciones,
       CASE WHEN COL_LENGTH(N'dbo.usuarios_accesos', N'CancelarAdecuaciones') IS NULL THEN N'FALTA' ELSE N'OK' END AS CancelarAdecuaciones,
       CASE WHEN COL_LENGTH(N'dbo.bitacora_logs', N'EntidadId') IS NULL THEN N'FALTA' ELSE N'OK' END AS HistorialBitacora;
SELECT Entidad, COUNT(*) AS Movimientos FROM dbo.bitacora_logs WHERE Entidad IS NOT NULL GROUP BY Entidad;
GO
