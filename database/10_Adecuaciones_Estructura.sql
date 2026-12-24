/* =====================================================================================
   SIAP · 10 · Estructura del módulo de Adecuaciones (etapa 1)
   -------------------------------------------------------------------------------------
   Se puede ejecutar más de una vez. No borra datos.

   Modelo:  oficio de Hacienda  ->  una o varias adecuaciones (solicitudes de SIAHE)
            ->  movimientos por clave (T/O, importe)  ->  calendario DE–AL por movimiento
            ->  afectaciones aplicadas a cada clave (lo que se apartó, lo que se sumó, lo revertido)

   Catálogos nuevos (prefijo cat_adecuacion_):
     cat_adecuacion_estatus     En formulación, En trámite, Registrada, Cancelada
     cat_adecuacion_operacion   T/O 1 a 7
     cat_adecuacion_tipo        ET Traspaso, EA Ampliación, ER Reducción, EL Liberación,
                                EC Recalendarización, Retención (inactiva por ahora)
     cat_adecuacion_regla       qué T/O se permite en cada tipo y con qué papel
   cat_tipoadecuacion (el anterior) NO se toca: lo siguen usando las pantallas actuales.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

-------------------------------------------------------------------------- 1. Catálogos
IF OBJECT_ID(N'dbo.cat_adecuacion_estatus', N'U') IS NULL
    CREATE TABLE dbo.cat_adecuacion_estatus (
        Id            INT           NOT NULL PRIMARY KEY,
        Clave         NVARCHAR(20)  NOT NULL UNIQUE,
        Nombre        NVARCHAR(50)  NOT NULL,
        ImpactaClave  BIT           NOT NULL,   -- ¿sus movimientos están aplicados a las claves?
        Cancelable    BIT           NOT NULL,
        Orden         INT           NOT NULL
    );
MERGE dbo.cat_adecuacion_estatus AS d
USING (VALUES (1, N'FORMULACION', N'En formulación', 0, 1, 1),
              (2, N'TRAMITE',     N'En trámite',     1, 1, 2),
              (3, N'REGISTRADA',  N'Registrada',     1, 0, 3),
              (4, N'CANCELADA',   N'Cancelada',      0, 0, 4)) AS s (Id, Clave, Nombre, ImpactaClave, Cancelable, Orden)
   ON d.Id = s.Id
WHEN MATCHED THEN UPDATE SET d.Clave = s.Clave, d.Nombre = s.Nombre, d.ImpactaClave = s.ImpactaClave, d.Cancelable = s.Cancelable, d.Orden = s.Orden
WHEN NOT MATCHED THEN INSERT (Id, Clave, Nombre, ImpactaClave, Cancelable, Orden) VALUES (s.Id, s.Clave, s.Nombre, s.ImpactaClave, s.Cancelable, s.Orden);

IF OBJECT_ID(N'dbo.cat_adecuacion_operacion', N'U') IS NULL
    CREATE TABLE dbo.cat_adecuacion_operacion (
        Id      INT           NOT NULL PRIMARY KEY,     -- el número de T/O del oficio
        Nombre  NVARCHAR(50)  NOT NULL,
        Signo   SMALLINT      NOT NULL,                 -- +1 suma a la clave, -1 resta, 0 especial
        Activo  BIT           NOT NULL
    );
MERGE dbo.cat_adecuacion_operacion AS d
USING (VALUES (1, N'Incremento', 1, 1), (2, N'Decremento', -1, 1), (3, N'Ampliación', 1, 1),
              (4, N'Reducción', -1, 1), (5, N'Liberación', 0, 1), (6, N'Retención', 0, 0),
              (7, N'Recalendarización', 0, 0)) AS s (Id, Nombre, Signo, Activo)
   ON d.Id = s.Id
WHEN MATCHED THEN UPDATE SET d.Nombre = s.Nombre, d.Signo = s.Signo, d.Activo = s.Activo
WHEN NOT MATCHED THEN INSERT (Id, Nombre, Signo, Activo) VALUES (s.Id, s.Nombre, s.Signo, s.Activo);

IF OBJECT_ID(N'dbo.cat_adecuacion_tipo', N'U') IS NULL
    CREATE TABLE dbo.cat_adecuacion_tipo (
        Id          INT           NOT NULL PRIMARY KEY,
        Clave       NVARCHAR(4)   NOT NULL UNIQUE,     -- letras de la solicitud: 21111206ET10062
        Nombre      NVARCHAR(50)  NOT NULL,
        MismaClave  BIT           NOT NULL,            -- recalendarización: cede y recibe la misma clave
        AfectaModificado BIT      NOT NULL,            -- ¿cambia aumentos/disminuciones?
        Activo      BIT           NOT NULL
    );
MERGE dbo.cat_adecuacion_tipo AS d
USING (VALUES (1, N'ET', N'Traspaso',          0, 1, 1),
              (2, N'EA', N'Ampliación',        0, 1, 1),
              (3, N'ER', N'Reducción',         0, 1, 1),
              (4, N'EL', N'Liberación',        0, 0, 1),
              (5, N'EC', N'Recalendarización', 1, 0, 1),
              (6, N'RT', N'Retención',         0, 0, 0)) AS s (Id, Clave, Nombre, MismaClave, AfectaModificado, Activo)
   ON d.Id = s.Id
WHEN MATCHED THEN UPDATE SET d.Clave = s.Clave, d.Nombre = s.Nombre, d.MismaClave = s.MismaClave, d.AfectaModificado = s.AfectaModificado, d.Activo = s.Activo
WHEN NOT MATCHED THEN INSERT (Id, Clave, Nombre, MismaClave, AfectaModificado, Activo) VALUES (s.Id, s.Clave, s.Nombre, s.MismaClave, s.AfectaModificado, s.Activo);

-- Qué T/O se permite en cada tipo y con qué papel (CEDE, RECIBE, LIBERA, CONTRAPARTE)
IF OBJECT_ID(N'dbo.cat_adecuacion_regla', N'U') IS NULL
    CREATE TABLE dbo.cat_adecuacion_regla (
        TipoId       INT          NOT NULL REFERENCES dbo.cat_adecuacion_tipo (Id),
        OperacionId  INT          NOT NULL REFERENCES dbo.cat_adecuacion_operacion (Id),
        Papel        NVARCHAR(12) NOT NULL,
        CuentaEnTotal BIT         NOT NULL,   -- ¿su suma debe ser igual al total de la adecuación?
        PRIMARY KEY (TipoId, OperacionId)
    );
MERGE dbo.cat_adecuacion_regla AS d
USING (VALUES (1, 2, N'CEDE', 1), (1, 1, N'RECIBE', 1),
              (2, 3, N'RECIBE', 1), (2, 4, N'CONTRAPARTE', 0),
              (3, 4, N'CEDE', 1), (3, 3, N'CONTRAPARTE', 0),
              (4, 5, N'LIBERA', 1),
              (5, 2, N'CEDE', 1), (5, 1, N'RECIBE', 1)) AS s (TipoId, OperacionId, Papel, CuentaEnTotal)
   ON d.TipoId = s.TipoId AND d.OperacionId = s.OperacionId
WHEN MATCHED THEN UPDATE SET d.Papel = s.Papel, d.CuentaEnTotal = s.CuentaEnTotal
WHEN NOT MATCHED THEN INSERT (TipoId, OperacionId, Papel, CuentaEnTotal) VALUES (s.TipoId, s.OperacionId, s.Papel, s.CuentaEnTotal);
GO

-------------------------------------------------------------------------- 2. Oficios
IF OBJECT_ID(N'dbo.oficios_adecuacion', N'U') IS NULL
    CREATE TABLE dbo.oficios_adecuacion (
        Id               INT IDENTITY(1,1) PRIMARY KEY,
        Ejercicio        INT            NOT NULL,
        NumOficio        NVARCHAR(100)  NOT NULL,     -- SH/SUBE/3408/2021
        Fecha            DATE           NULL,
        Asunto           NVARCHAR(500)  NULL,
        OficioSolicitud  NVARCHAR(200)  NULL,         -- oficio de la Secretaría al que responde
        MontoAutorizado  DECIMAL(18,2)  NULL,
        Observaciones    NVARCHAR(1000) NULL,
        ArchivoCaratula  NVARCHAR(500)  NULL,         -- ruta relativa del PDF escaneado
        UsuarioId        INT            NULL,
        FechaCreacion    DATETIME2(0)   NOT NULL CONSTRAINT DF_oficios_adecuacion_FechaCreacion DEFAULT (SYSDATETIME()),
        CONSTRAINT UX_oficios_adecuacion UNIQUE (Ejercicio, NumOficio)
    );
GO

-------------------------------------------------------------------------- 3. Adecuaciones (columnas nuevas)
IF COL_LENGTH(N'dbo.adecuaciones', N'OficioId') IS NULL
    ALTER TABLE dbo.adecuaciones ADD OficioId INT NULL CONSTRAINT FK_adecuaciones_oficio REFERENCES dbo.oficios_adecuacion (Id);
IF COL_LENGTH(N'dbo.adecuaciones', N'Ejercicio') IS NULL         ALTER TABLE dbo.adecuaciones ADD Ejercicio INT NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'TipoId') IS NULL
    ALTER TABLE dbo.adecuaciones ADD TipoId INT NULL CONSTRAINT FK_adecuaciones_tipo REFERENCES dbo.cat_adecuacion_tipo (Id);
IF COL_LENGTH(N'dbo.adecuaciones', N'EstatusId') IS NULL
    ALTER TABLE dbo.adecuaciones ADD EstatusId INT NOT NULL CONSTRAINT DF_adecuaciones_EstatusId DEFAULT (1)
        CONSTRAINT FK_adecuaciones_estatus REFERENCES dbo.cat_adecuacion_estatus (Id);
IF COL_LENGTH(N'dbo.adecuaciones', N'Origen') IS NULL            ALTER TABLE dbo.adecuaciones ADD Origen NVARCHAR(10) NULL;   -- MANUAL / PDF
IF COL_LENGTH(N'dbo.adecuaciones', N'Concepto') IS NULL          ALTER TABLE dbo.adecuaciones ADD Concepto NVARCHAR(1000) NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'ArchivoPdf') IS NULL        ALTER TABLE dbo.adecuaciones ADD ArchivoPdf NVARCHAR(500) NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'UsuarioId') IS NULL         ALTER TABLE dbo.adecuaciones ADD UsuarioId INT NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'FechaTramite') IS NULL      ALTER TABLE dbo.adecuaciones ADD FechaTramite DATETIME2(0) NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'FechaRegistro') IS NULL     ALTER TABLE dbo.adecuaciones ADD FechaRegistro DATETIME2(0) NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'FechaCancelacion') IS NULL  ALTER TABLE dbo.adecuaciones ADD FechaCancelacion DATETIME2(0) NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'MotivoCancelacion') IS NULL ALTER TABLE dbo.adecuaciones ADD MotivoCancelacion NVARCHAR(500) NULL;
IF COL_LENGTH(N'dbo.adecuaciones', N'FechaModificacion') IS NULL ALTER TABLE dbo.adecuaciones ADD FechaModificacion DATETIME2(0) NULL;
GO
-- Una solicitud no se repite en el ejercicio
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_adecuaciones_Ejercicio_Solicitud')
    CREATE UNIQUE INDEX UX_adecuaciones_Ejercicio_Solicitud ON dbo.adecuaciones (Ejercicio, NumSolicitud)
        WHERE Ejercicio IS NOT NULL AND NumSolicitud IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_adecuaciones_Oficio')
    CREATE INDEX IX_adecuaciones_Oficio ON dbo.adecuaciones (OficioId);
GO

-------------------------------------------------------------------------- 4. Movimientos (columnas nuevas)
IF COL_LENGTH(N'dbo.adecuacionmovimientos', N'Secuencia') IS NULL     ALTER TABLE dbo.adecuacionmovimientos ADD Secuencia INT NULL;
IF COL_LENGTH(N'dbo.adecuacionmovimientos', N'OperacionId') IS NULL
    ALTER TABLE dbo.adecuacionmovimientos ADD OperacionId INT NULL CONSTRAINT FK_adecmov_operacion REFERENCES dbo.cat_adecuacion_operacion (Id);
IF COL_LENGTH(N'dbo.adecuacionmovimientos', N'PorLiberar') IS NULL    ALTER TABLE dbo.adecuacionmovimientos ADD PorLiberar DECIMAL(18,2) NOT NULL CONSTRAINT DF_adecmov_PorLiberar DEFAULT (0);
IF COL_LENGTH(N'dbo.adecuacionmovimientos', N'EsContraparte') IS NULL ALTER TABLE dbo.adecuacionmovimientos ADD EsContraparte BIT NOT NULL CONSTRAINT DF_adecmov_EsContraparte DEFAULT (0);
IF COL_LENGTH(N'dbo.adecuacionmovimientos', N'EsClaveNueva') IS NULL  ALTER TABLE dbo.adecuacionmovimientos ADD EsClaveNueva BIT NOT NULL CONSTRAINT DF_adecmov_EsClaveNueva DEFAULT (0);
IF COL_LENGTH(N'dbo.adecuacionmovimientos', N'Papel') IS NULL         ALTER TABLE dbo.adecuacionmovimientos ADD Papel NVARCHAR(12) NULL;
GO
-------------------------------------------------------------------------- 5. Calendario del movimiento (DE–AL, tal como viene en el oficio)
IF OBJECT_ID(N'dbo.adecuacion_calendario', N'U') IS NULL
    CREATE TABLE dbo.adecuacion_calendario (
        Id            INT IDENTITY(1,1) PRIMARY KEY,
        MovimientoId  INT            NOT NULL REFERENCES dbo.adecuacionmovimientos (Id) ON DELETE CASCADE,
        Linea         INT            NOT NULL,
        MesDe         TINYINT        NOT NULL,
        MesAl         TINYINT        NOT NULL,
        ImporteMes    DECIMAL(18,2)  NOT NULL,
        CONSTRAINT CK_adecuacion_calendario_meses CHECK (MesDe BETWEEN 0 AND 12 AND MesAl BETWEEN MesDe AND 12
                                                         AND (MesDe > 0 OR MesAl = 0)),
        CONSTRAINT CK_adecuacion_calendario_importe CHECK (ImporteMes > 0)
    );
GO

-------------------------------------------------------------------------- 6. Afectaciones aplicadas a cada clave (base del kardex)
-- Un renglón por movimiento y etapa:
--   APARTADO     lo que la clave cede: se aplica al pasar a trámite
--   POR_RECIBIR  lo que la clave recibe: se aplica al registrar (antes no se puede ministrar)
-- Estado: PENDIENTE (aún no aplicado), APLICADO, REVERTIDO (cancelación), DESCARTADO (cancelación de pendiente)
IF OBJECT_ID(N'dbo.presupuesto_afectaciones', N'U') IS NULL
    CREATE TABLE dbo.presupuesto_afectaciones (
        Id                          INT IDENTITY(1,1) PRIMARY KEY,
        PresupuestoCalendarizadoId  INT            NOT NULL REFERENCES dbo.presupuestocalendarizado (Id),
        AdecuacionId                INT            NOT NULL REFERENCES dbo.adecuaciones (Id),
        MovimientoId                INT            NOT NULL REFERENCES dbo.adecuacionmovimientos (Id),
        Etapa                       NVARCHAR(12)   NOT NULL,
        Estado                      NVARCHAR(12)   NOT NULL,
        PorLiberar DECIMAL(18,2) NOT NULL DEFAULT 0,
        Enero DECIMAL(18,2) NOT NULL DEFAULT 0, Febrero DECIMAL(18,2) NOT NULL DEFAULT 0, Marzo DECIMAL(18,2) NOT NULL DEFAULT 0,
        Abril DECIMAL(18,2) NOT NULL DEFAULT 0, Mayo DECIMAL(18,2) NOT NULL DEFAULT 0, Junio DECIMAL(18,2) NOT NULL DEFAULT 0,
        Julio DECIMAL(18,2) NOT NULL DEFAULT 0, Agosto DECIMAL(18,2) NOT NULL DEFAULT 0, Septiembre DECIMAL(18,2) NOT NULL DEFAULT 0,
        Octubre DECIMAL(18,2) NOT NULL DEFAULT 0, Noviembre DECIMAL(18,2) NOT NULL DEFAULT 0, Diciembre DECIMAL(18,2) NOT NULL DEFAULT 0,
        Aumentos       DECIMAL(18,2) NOT NULL DEFAULT 0,
        Disminuciones  DECIMAL(18,2) NOT NULL DEFAULT 0,
        FechaCreacion  DATETIME2(0)  NOT NULL CONSTRAINT DF_presupuesto_afectaciones_Fecha DEFAULT (SYSDATETIME()),
        FechaAplicacion DATETIME2(0) NULL,
        FechaReversion DATETIME2(0)  NULL,
        UsuarioId      INT           NULL,
        CONSTRAINT CK_presupuesto_afectaciones_Etapa CHECK (Etapa IN (N'APARTADO', N'POR_RECIBIR')),
        CONSTRAINT CK_presupuesto_afectaciones_Estado CHECK (Estado IN (N'PENDIENTE', N'APLICADO', N'REVERTIDO', N'DESCARTADO'))
    );
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_presupuesto_afectaciones_Clave')
    CREATE INDEX IX_presupuesto_afectaciones_Clave ON dbo.presupuesto_afectaciones (PresupuestoCalendarizadoId, Estado);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_presupuesto_afectaciones_Adecuacion')
    CREATE INDEX IX_presupuesto_afectaciones_Adecuacion ON dbo.presupuesto_afectaciones (AdecuacionId);
GO

-------------------------------------------------------------------------- 7. Comprobación
SELECT N'cat_adecuacion_estatus' AS Tabla, COUNT(*) AS Registros FROM dbo.cat_adecuacion_estatus
UNION ALL SELECT N'cat_adecuacion_operacion', COUNT(*) FROM dbo.cat_adecuacion_operacion
UNION ALL SELECT N'cat_adecuacion_tipo', COUNT(*) FROM dbo.cat_adecuacion_tipo
UNION ALL SELECT N'cat_adecuacion_regla', COUNT(*) FROM dbo.cat_adecuacion_regla
UNION ALL SELECT N'oficios_adecuacion', COUNT(*) FROM dbo.oficios_adecuacion
UNION ALL SELECT N'adecuacion_calendario', COUNT(*) FROM dbo.adecuacion_calendario
UNION ALL SELECT N'presupuesto_afectaciones', COUNT(*) FROM dbo.presupuesto_afectaciones;
PRINT N'Listo: estructura de adecuaciones creada.';
