/* =====================================================================================
   SIAP · 15 · Ministraciones: estructura nueva (detalle por clave)
   -------------------------------------------------------------------------------------
   Compatible con SQL Server 2012. Se puede ejecutar más de una vez (no duplica nada).
   Se ejecuta sobre SIAP_DB (línea USE de abajo) y se detiene si la base no es la de SIAP.

   Crea:
     ministracion              encabezado del volante: folio, mes, tipo, importe, oficio (fuente), estatus
     ministracion_enlace       renglones del volante: TR FTE SFTE RM PF DM PROY(GA) + importe
     ministracion_clave        detalle: cada clave que recibe, con su mes e importe
     ministracion_cancelacion  bitácora de cancelaciones (total o por clave)
     vw_ministrado_clave_mes   lo ministrado por clave y mes (lo leen Detalle de clave,
                               Archivo maestro y la validación de adecuaciones)
   Y deja la columna presupuestocalendarizado.Ministrado igual a lo ministrado (el sistema la
   mantiene al registrar y cancelar; el Dashboard la usa).

   NO toca las tablas anteriores (ministraciones, cancelaciones_ministraciones) ni sus
   catálogos. Quedan como estaban; el módulo nuevo ya no las usa.

   Estatus de la ministración:  1 BORRADOR (no cuenta) · 2 REGISTRADA · 3 CANCELADA
   Fuente (oficio):  INICIAL = oficio del presupuesto inicial (carga) · ADECUACION = oficio de autorización
   ===================================================================================== */
USE [SIAP_DB];   -- si en tu servidor la base se llama distinto, cambia este nombre
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
-- Seguridad: si esta no es la base de SIAP, no se ejecuta nada de lo que sigue
IF OBJECT_ID(N'dbo.presupuestocalendarizado', N'U') IS NULL
BEGIN
    DECLARE @db NVARCHAR(128) = DB_NAME();
    RAISERROR(N'La base actual (%s) no tiene la tabla presupuestocalendarizado: no es la base de SIAP. No se ejecutó nada.', 16, 1, @db);
    SET NOEXEC ON;
END
GO

-------------------------------------------------------------------------- 1. Encabezado
IF OBJECT_ID(N'dbo.ministracion', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ministracion (
        Id                  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ministracion PRIMARY KEY,
        Ejercicio           INT            NOT NULL,
        Folio               NVARCHAR(30)   NOT NULL,      -- 202601-MM00047
        TipoFolio           NVARCHAR(4)    NOT NULL,      -- MM, MD, MV ... (sale del folio)
        Mes                 TINYINT        NOT NULL,      -- mes de la ministración (1-12)
        TipoClave           NVARCHAR(10)   NULL,          -- 0001
        TipoDescripcion     NVARCHAR(300)  NULL,          -- PROYECTO INSTITUCIONAL: GASTOS DE OPERACIÓN ...
        FechaVolante        DATE           NULL,          -- fecha del volante (Tuxtla Gutiérrez, a ...)
        Importe             DECIMAL(18,2)  NOT NULL,
        Concepto            NVARCHAR(500)  NULL,
        FuenteTipo          NVARCHAR(12)   NOT NULL,      -- INICIAL / ADECUACION
        CargaId             INT            NULL,          -- carga del presupuesto inicial (FuenteTipo INICIAL)
        OficioId            INT            NULL,          -- oficios_adecuacion (FuenteTipo ADECUACION)
        NumOficio           NVARCHAR(100)  NULL,          -- copia del número de oficio, para listados
        EstatusId           TINYINT        NOT NULL CONSTRAINT DF_ministracion_Estatus DEFAULT (1),
        ArchivoVolante      NVARCHAR(500)  NULL,          -- PDF escaneado del volante (opcional)
        UsuarioId           INT            NULL,
        FechaCreacion       DATETIME2(0)   NOT NULL CONSTRAINT DF_ministracion_FechaCreacion DEFAULT (SYSDATETIME()),
        FechaRegistro       DATETIME2(0)   NULL,
        FechaModificacion   DATETIME2(0)   NULL,
        FechaCancelacion    DATETIME2(0)   NULL,
        MotivoCancelacion   NVARCHAR(500)  NULL,
        CONSTRAINT UX_ministracion_Folio UNIQUE (Ejercicio, Folio),
        CONSTRAINT CK_ministracion_Mes CHECK (Mes BETWEEN 1 AND 12),
        CONSTRAINT CK_ministracion_Estatus CHECK (EstatusId IN (1, 2, 3)),
        CONSTRAINT CK_ministracion_Fuente CHECK (FuenteTipo IN (N'INICIAL', N'ADECUACION')),
        CONSTRAINT CK_ministracion_Importe CHECK (Importe > 0)
    );
    PRINT N'Tabla ministracion creada.';
END
GO
IF OBJECT_ID(N'dbo.oficios_adecuacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ministracion_oficio')
    ALTER TABLE dbo.ministracion ADD CONSTRAINT FK_ministracion_oficio FOREIGN KEY (OficioId) REFERENCES dbo.oficios_adecuacion (Id);
IF OBJECT_ID(N'dbo.tblp_pre_historialcargamasiva', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ministracion_carga')
    ALTER TABLE dbo.ministracion ADD CONSTRAINT FK_ministracion_carga FOREIGN KEY (CargaId) REFERENCES dbo.tblp_pre_historialcargamasiva (id);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ministracion_Mes')
    CREATE INDEX IX_ministracion_Mes ON dbo.ministracion (Ejercicio, Mes, EstatusId);
GO

-------------------------------------------------------------------------- 2. Renglones del volante (enlace)
IF OBJECT_ID(N'dbo.ministracion_enlace', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ministracion_enlace (
        Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ministracion_enlace PRIMARY KEY,
        MinistracionId  INT            NOT NULL CONSTRAINT FK_ministracion_enlace_min REFERENCES dbo.ministracion (Id),
        Renglon         INT            NOT NULL,
        TR              NVARCHAR(5)    NOT NULL,   -- tipo de recurso
        FF              NVARCHAR(5)    NOT NULL,   -- FTE: fuente de financiamiento
        SFF             NVARCHAR(5)    NOT NULL,   -- SFTE: subfuente
        RA              NVARCHAR(5)    NOT NULL,   -- RM: ramo
        PF              NVARCHAR(10)   NOT NULL,   -- programa fondo (C001-00)
        DM              NVARCHAR(5)    NOT NULL,   -- dígito de ministración
        GA              NVARCHAR(5)    NOT NULL,   -- PROY: asignación del gasto (A, G, B ...)
        Importe         DECIMAL(18,2)  NOT NULL,
        Descripcion     NVARCHAR(500)  NULL,       -- "Fondo General de Participaciones 2026" (opcional)
        CONSTRAINT UX_ministracion_enlace UNIQUE (MinistracionId, Renglon),
        CONSTRAINT CK_ministracion_enlace_Importe CHECK (Importe > 0)
    );
    PRINT N'Tabla ministracion_enlace creada.';
END
GO

-------------------------------------------------------------------------- 3. Detalle por clave
IF OBJECT_ID(N'dbo.ministracion_clave', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ministracion_clave (
        Id                          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ministracion_clave PRIMARY KEY,
        MinistracionId              INT            NOT NULL CONSTRAINT FK_ministracion_clave_min REFERENCES dbo.ministracion (Id),
        EnlaceId                    INT            NOT NULL CONSTRAINT FK_ministracion_clave_enlace REFERENCES dbo.ministracion_enlace (Id),
        PresupuestoCalendarizadoId  INT            NOT NULL CONSTRAINT FK_ministracion_clave_pc REFERENCES dbo.presupuestocalendarizado (Id),
        ClavePresupuestal           NVARCHAR(100)  NOT NULL,
        Mes                         TINYINT        NOT NULL,
        Importe                     DECIMAL(18,2)  NOT NULL,
        Cancelado                   DECIMAL(18,2)  NOT NULL CONSTRAINT DF_ministracion_clave_Cancelado DEFAULT (0),
        CONSTRAINT UX_ministracion_clave UNIQUE (MinistracionId, PresupuestoCalendarizadoId),
        CONSTRAINT CK_ministracion_clave_Mes CHECK (Mes BETWEEN 1 AND 12),
        CONSTRAINT CK_ministracion_clave_Importe CHECK (Importe > 0 AND Cancelado >= 0 AND Cancelado <= Importe)
    );
    PRINT N'Tabla ministracion_clave creada.';
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ministracion_clave_Clave')
    CREATE INDEX IX_ministracion_clave_Clave ON dbo.ministracion_clave (PresupuestoCalendarizadoId, Mes) INCLUDE (Importe, Cancelado, MinistracionId);
GO

-------------------------------------------------------------------------- 4. Cancelaciones
IF OBJECT_ID(N'dbo.ministracion_cancelacion', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ministracion_cancelacion (
        Id              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ministracion_cancelacion PRIMARY KEY,
        MinistracionId  INT            NOT NULL CONSTRAINT FK_ministracion_cancelacion_min REFERENCES dbo.ministracion (Id),
        ClaveId         INT            NULL,       -- ministracion_clave.Id; NULL = cancelación total
        Importe         DECIMAL(18,2)  NOT NULL,
        Motivo          NVARCHAR(500)  NOT NULL,
        UsuarioId       INT            NULL,
        Fecha           DATETIME2(0)   NOT NULL CONSTRAINT DF_ministracion_cancelacion_Fecha DEFAULT (SYSDATETIME())
    );
    PRINT N'Tabla ministracion_cancelacion creada.';
END
GO

-------------------------------------------------------------------------- 5. Vista: lo ministrado por clave y mes
-- Ministrado = lo neto de las REGISTRADAS. MinistradoBruto y Cancelado incluyen las canceladas
-- (el calendario de la clave muestra lo cancelado). Igual que en el script 16.
IF OBJECT_ID(N'dbo.vw_ministrado_clave_mes', N'V') IS NOT NULL DROP VIEW dbo.vw_ministrado_clave_mes;
GO
CREATE VIEW dbo.vw_ministrado_clave_mes
AS
SELECT c.PresupuestoCalendarizadoId, c.ClavePresupuestal, m.Ejercicio, c.Mes,
       SUM(CASE WHEN m.EstatusId = 2 THEN c.Importe - c.Cancelado ELSE 0 END) AS Ministrado,
       SUM(c.Importe) AS MinistradoBruto,
       SUM(c.Cancelado) AS Cancelado
FROM dbo.ministracion_clave c
JOIN dbo.ministracion m ON m.Id = c.MinistracionId
WHERE m.EstatusId IN (2, 3)
GROUP BY c.PresupuestoCalendarizadoId, c.ClavePresupuestal, m.Ejercicio, c.Mes;
GO

-------------------------------------------------------------------------- 6. Columna Ministrado de las claves
-- La columna presupuestocalendarizado.Ministrado queda igual a lo ministrado registrado (el sistema la
-- mantiene al registrar y al cancelar). Aquí se iguala una vez; repetirlo no cambia nada.
UPDATE p SET Ministrado = ISNULL(v.Ministrado, 0)
FROM dbo.presupuestocalendarizado p
LEFT JOIN (SELECT PresupuestoCalendarizadoId, SUM(Ministrado) AS Ministrado FROM dbo.vw_ministrado_clave_mes GROUP BY PresupuestoCalendarizadoId) v
       ON v.PresupuestoCalendarizadoId = p.Id
WHERE ISNULL(p.Ministrado, 0) <> ISNULL(v.Ministrado, 0);
PRINT CONCAT(N'Columna Ministrado igualada en ', @@ROWCOUNT, N' clave(s).');
GO

-------------------------------------------------------------------------- 7. Comprobación
SELECT N'ministracion' AS Tabla, COUNT(*) AS Registros FROM dbo.ministracion
UNION ALL SELECT N'ministracion_enlace', COUNT(*) FROM dbo.ministracion_enlace
UNION ALL SELECT N'ministracion_clave', COUNT(*) FROM dbo.ministracion_clave
UNION ALL SELECT N'ministracion_cancelacion', COUNT(*) FROM dbo.ministracion_cancelacion;
SELECT CASE WHEN OBJECT_ID(N'dbo.vw_ministrado_clave_mes', N'V') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Vista_vw_ministrado_clave_mes;
GO
SET NOEXEC OFF;
GO
