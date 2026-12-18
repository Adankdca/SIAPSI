/* =====================================================================================
   SIAP · 17 · Cancelaciones de ministración
   -------------------------------------------------------------------------------------
   Compatible con SQL Server 2012. Se puede ejecutar más de una vez (no duplica ni borra nada).
   Requiere los scripts 15 y 16 (tablas de ministración).

   Una cancelación de ministración (documento OM de Finanzas, p. ej. 21111206OM10008) quita
   de una o varias claves lo ministrado en un mes con una orden de ministración:
     - Estatus como las adecuaciones: 1 Formulación, 2 En trámite, 3 Registrada, 4 Cancelada.
     - Desde EN TRÁMITE ya aplica: sube el Cancelado de la ministración (baja lo ministrado del mes)
       y le quita ese importe al calendario del MES DE LA MINISTRACIÓN (no al mes actual), para que
       no se vuelva a ministrar. El recurso queda en una posición virtual de la cancelación.
     - Después se amarra, por el total, con UNA adecuación:
         traspaso compensado (ET): otra clave lo recibe en el mes actual o después;
         reducción líquida   (ER): regresa a Hacienda.
   Tablas:
     cancelacion_ministracion       encabezado (documento, fecha, abono, estatus)
     cancelacion_ministracion_det   renglones (clave, mes, orden de ministración, importe)
     cancelacion_ministracion_aplic qué renglón de ministracion_clave se canceló y cuánto (para revertir)
     adecuaciones.CancelacionId     la adecuación que usa el recurso de la cancelación
   ===================================================================================== */
USE [SIAP_DB];   -- si en tu servidor la base se llama distinto, cambia este nombre
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
IF OBJECT_ID(N'dbo.presupuestocalendarizado', N'U') IS NULL OR OBJECT_ID(N'dbo.ministracion_clave', N'U') IS NULL
   OR COL_LENGTH(N'dbo.ministracion_clave', N'OficioId') IS NULL
BEGIN
    DECLARE @db NVARCHAR(128) = DB_NAME();
    RAISERROR(N'La base actual (%s) no es la de SIAP o le faltan los scripts 15 y 16. No se ejecutó nada.', 16, 1, @db);
    SET NOEXEC ON;
END
GO

IF OBJECT_ID(N'dbo.cancelacion_ministracion', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.cancelacion_ministracion
    (
        Id                INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_cancelacion_ministracion PRIMARY KEY,
        Ejercicio         INT            NOT NULL,
        NumDocumento      NVARCHAR(30)   NOT NULL,              -- 21111206OM10008
        Fecha             DATE           NULL,
        Importe           DECIMAL(18,2)  NOT NULL CONSTRAINT DF_cancmin_Importe DEFAULT (0),   -- ABONO del documento
        Concepto          NVARCHAR(500)  NULL,
        EstatusId         TINYINT        NOT NULL CONSTRAINT DF_cancmin_Estatus DEFAULT (1),   -- 1 Formulación, 2 Trámite, 3 Registrada, 4 Cancelada
        Origen            NVARCHAR(10)   NOT NULL CONSTRAINT DF_cancmin_Origen DEFAULT (N'MANUAL'), -- MANUAL o PDF
        ArchivoPdf        NVARCHAR(300)  NULL,
        UsuarioId         INT            NULL,
        FechaCreacion     DATETIME2(0)   NOT NULL CONSTRAINT DF_cancmin_FCrea DEFAULT (SYSDATETIME()),
        FechaModificacion DATETIME2(0)   NULL,
        FechaTramite      DATETIME2(0)   NULL,
        FechaRegistro     DATETIME2(0)   NULL,
        FechaCancelacion  DATETIME2(0)   NULL,
        MotivoCancelacion NVARCHAR(500)  NULL,
        CONSTRAINT CK_cancmin_Estatus CHECK (EstatusId IN (1, 2, 3, 4))
    );
    CREATE UNIQUE INDEX UX_cancmin_doc ON dbo.cancelacion_ministracion (Ejercicio, NumDocumento);
    PRINT N'Tabla cancelacion_ministracion creada.';
END
GO
IF OBJECT_ID(N'dbo.cancelacion_ministracion_det', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.cancelacion_ministracion_det
    (
        Id                         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_cancmin_det PRIMARY KEY,
        CancelacionId              INT           NOT NULL CONSTRAINT FK_cancmin_det_cab REFERENCES dbo.cancelacion_ministracion (Id),
        Renglon                    INT           NOT NULL,
        PresupuestoCalendarizadoId INT           NULL CONSTRAINT FK_cancmin_det_clave REFERENCES dbo.presupuestocalendarizado (Id),
        ClavePresupuestal          NVARCHAR(100) NOT NULL,
        Mes                        TINYINT       NOT NULL,     -- mes de la ministración que se cancela
        Folio                      NVARCHAR(30)  NOT NULL,     -- orden de ministración, p. ej. 202603-MM00859
        MinistracionId             INT           NULL CONSTRAINT FK_cancmin_det_min REFERENCES dbo.ministracion (Id),
        Importe                    DECIMAL(18,2) NOT NULL,
        SaldoMesDocumento          DECIMAL(18,2) NULL,         -- "Saldo del mes" que trae el documento (informativo)
        CONSTRAINT CK_cancmin_det_Mes CHECK (Mes BETWEEN 1 AND 12),
        CONSTRAINT CK_cancmin_det_Imp CHECK (Importe > 0)
    );
    CREATE INDEX IX_cancmin_det_cab ON dbo.cancelacion_ministracion_det (CancelacionId);
    PRINT N'Tabla cancelacion_ministracion_det creada.';
END
GO
IF OBJECT_ID(N'dbo.cancelacion_ministracion_aplic', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.cancelacion_ministracion_aplic
    (
        Id                   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_cancmin_aplic PRIMARY KEY,
        DetalleId            INT           NOT NULL CONSTRAINT FK_cancmin_aplic_det REFERENCES dbo.cancelacion_ministracion_det (Id),
        MinistracionClaveId  INT           NOT NULL CONSTRAINT FK_cancmin_aplic_mc REFERENCES dbo.ministracion_clave (Id),
        Importe              DECIMAL(18,2) NOT NULL,
        Revertido            BIT           NOT NULL CONSTRAINT DF_cancmin_aplic_Rev DEFAULT (0),
        FechaAplicacion      DATETIME2(0)  NOT NULL CONSTRAINT DF_cancmin_aplic_F DEFAULT (SYSDATETIME()),
        FechaReversion       DATETIME2(0)  NULL
    );
    CREATE INDEX IX_cancmin_aplic_mc ON dbo.cancelacion_ministracion_aplic (MinistracionClaveId);
    PRINT N'Tabla cancelacion_ministracion_aplic creada.';
END
GO
-- La adecuación (traspaso compensado o reducción líquida) que usa el recurso de una cancelación
IF COL_LENGTH(N'dbo.adecuaciones', N'CancelacionId') IS NULL
    ALTER TABLE dbo.adecuaciones ADD CancelacionId INT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_adecuaciones_cancelacion')
    ALTER TABLE dbo.adecuaciones ADD CONSTRAINT FK_adecuaciones_cancelacion FOREIGN KEY (CancelacionId) REFERENCES dbo.cancelacion_ministracion (Id);
GO
-- Lo cancelado con documento por renglón de ministración (para el analítico y las validaciones)
IF OBJECT_ID(N'dbo.vw_cancelado_documento', N'V') IS NOT NULL DROP VIEW dbo.vw_cancelado_documento;
GO
CREATE VIEW dbo.vw_cancelado_documento
AS
SELECT a.MinistracionClaveId, SUM(a.Importe) AS Cancelado
FROM dbo.cancelacion_ministracion_aplic a
WHERE a.Revertido = 0
GROUP BY a.MinistracionClaveId;
GO

SELECT CASE WHEN OBJECT_ID(N'dbo.cancelacion_ministracion', N'U') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Tabla_cancelacion,
       CASE WHEN OBJECT_ID(N'dbo.cancelacion_ministracion_det', N'U') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Tabla_renglones,
       CASE WHEN OBJECT_ID(N'dbo.cancelacion_ministracion_aplic', N'U') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Tabla_aplicacion,
       CASE WHEN COL_LENGTH(N'dbo.adecuaciones', N'CancelacionId') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Adecuacion_CancelacionId,
       (SELECT COUNT(*) FROM dbo.cancelacion_ministracion) AS Cancelaciones;
GO
SET NOEXEC OFF;
GO
