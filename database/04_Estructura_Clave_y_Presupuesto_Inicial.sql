/* =====================================================================
   SIAP - Estructura de la clave presupuestal por año
          y soporte para la carga del presupuesto inicial (SQL Server)

   Crea / agrega:
     1. cat_estructuraclave     Segmentos de la clave por ejercicio (2025: 56, 2026: 58)
     2. vw_estructuraclave      La misma estructura con la posición calculada
     3. presupuesto_segmentos   El valor de cada segmento de cada clave
     4. presupuestocalendarizado: columnas Ejercicio y CargaId
     5. tblp_pre_historialcargamasiva: archivo, totales y advertencias de la carga
     6. tblc_SIAP_Configuracion: clave del organismo (21111206) si está vacía

   Se puede ejecutar más de una vez: no duplica nada.
   Ejecutar después de SIAP_DB_SQLServer.sql y 02_Tablas_Configuracion.sql.
   ===================================================================== */
USE [SIAP_DB];
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------- 1. Estructura de la clave por año ---------- */
IF OBJECT_ID(N'dbo.cat_estructuraclave', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.[cat_estructuraclave] (
        [Id]             INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_cat_estructuraclave] PRIMARY KEY,
        [Anio]           INT           NOT NULL,   -- ejercicio
        [Orden]          INT           NOT NULL,   -- 1, 2, 3... (la posición se calcula sumando longitudes)
        [Abreviatura]    NVARCHAR(10)  NOT NULL,   -- igual al encabezado de la hoja MAESTRO (UR, URO, FI...)
        [Nombre]         NVARCHAR(100) NOT NULL,
        [Longitud]       INT           NOT NULL CONSTRAINT [CK_cat_estructuraclave_Longitud] CHECK ([Longitud] > 0),
        [TablaCatalogo]  NVARCHAR(128) NULL,       -- catálogo para consultas; NULL = segmento sin catálogo
        [ColumnaClave]   NVARCHAR(128) NOT NULL CONSTRAINT [DF_cat_estructuraclave_ColumnaClave] DEFAULT (N'Clave'),
        [ColumnaPadre]   NVARCHAR(128) NULL,       -- columna del catálogo que apunta a su padre (catálogos jerárquicos)
        [SegmentoPadre]  NVARCHAR(10)  NULL,       -- abreviatura del segmento padre, u ORGPUB para el organismo
        [ColumnaFK]      NVARCHAR(128) NULL,       -- columna de presupuestocalendarizado que se llena con el Id del catálogo
        [Activo]         BIT           NOT NULL CONSTRAINT [DF_cat_estructuraclave_Activo] DEFAULT (1)
    );
    CREATE UNIQUE INDEX [UX_cat_estructuraclave_Orden] ON dbo.[cat_estructuraclave] ([Anio], [Orden]);
    CREATE UNIQUE INDEX [UX_cat_estructuraclave_Abrev] ON dbo.[cat_estructuraclave] ([Anio], [Abreviatura]);
END
GO

/* Estructura base (2025). Para un año nuevo se copia y se ajusta lo que cambie. */
DECLARE @base TABLE (Orden INT, Abrev NVARCHAR(10), Nombre NVARCHAR(100), Longitud INT,
                     Tabla NVARCHAR(128), ColPadre NVARCHAR(128), SegPadre NVARCHAR(10), ColFK NVARCHAR(128));
INSERT INTO @base VALUES
 ( 1, N'UR',   N'Unidad Responsable',               2, N'cat_ur',                          N'OrgPubId',        N'ORGPUB', NULL),
 ( 2, N'URO',  N'Unidad Responsable Operativa',     3, N'cat_unidadresponsableoperativa',  N'UrId',            N'UR',     N'UroId'),
 ( 3, N'FI',   N'Finalidad',                        1, N'cat_finalidad',                   NULL,               NULL,      N'FinalidadId'),
 ( 4, N'FU',   N'Función',                          1, N'cat_funcion',                     N'FinalidadId',     N'FI',     N'FuncionId'),
 ( 5, N'SF',   N'Subfunción',                       1, N'cat_subfuncion',                  N'FuncionId',       N'FU',     N'SubfuncionId'),
 ( 6, N'SSF',  N'Subsubfunción',                    1, N'cat_subsubfuncion',               N'SubfuncionId',    N'SF',     N'SubsubfuncionId'),
 ( 7, N'PS',   N'Programa Sectorial',               1, N'cat_programasectorial',           NULL,               NULL,      N'ProgramaSectorialId'),
 ( 8, N'PP',   N'Programa Presupuestario',          3, N'cat_programapresupuestario',      NULL,               NULL,      N'ProgramaPresupuestarioId'),
 ( 9, N'OA',   N'Origen de Asignación',             2, N'cat_origenasignacion',            NULL,               NULL,      N'OrigenAsignacionId'),
 (10, N'AI',   N'Actividad Institucional',          3, N'cat_actividadinstitucional',      NULL,               NULL,      N'ActividadInstitucionalId'),
 (11, N'PT',   N'Proyecto',                         4, NULL,                               NULL,               NULL,      NULL),
 (12, N'MPIO', N'Municipio',                        3, N'cat_municipio',                   NULL,               NULL,      N'MunicipioId'),
 (13, N'GA',   N'Grupo de Asignación',              1, N'cat_asignaciongasto',             NULL,               NULL,      N'AsignacionGastoId'),
 (14, N'OGC',  N'Clasificación Objeto del Gasto',   2, N'cat_objetogasto',                 NULL,               NULL,      N'ObjetoGastoId'),
 (15, N'OG',   N'Objeto del Gasto',                 5, N'cat_objetogastointegrar',         N'ObjetoGastoId',   N'OGC',    NULL),
 (16, N'GTO',  N'Orientación del Gasto',            2, N'cat_orientaciongasto',            NULL,               NULL,      N'OrientacionGastoId'),
 (17, N'AG',   N'Año de Gasto',                     2, N'cat_aniogasto',                   NULL,               NULL,      N'AnioGastoId'),
 (18, N'TG',   N'Tipo de Gasto',                    1, N'cat_tipogasto',                   NULL,               NULL,      N'TipoGastoId'),
 (19, N'TR',   N'Tipo de Recurso',                  1, N'cat_tiporecurso',                 NULL,               NULL,      N'TipoRecursoId'),
 (20, N'FF',   N'Fuente de Financiamiento',         1, N'cat_fuentefinanciamiento',        NULL,               NULL,      N'FuenteFinanciamientoId'),
 (21, N'SFF',  N'Subfuente de Financiamiento',      1, N'cat_subfuentefinanciamiento',     NULL,               NULL,      N'SubfuenteFinanciamientoId'),
 (22, N'RA',   N'Ramo',                             2, N'cat_ramo',                        NULL,               NULL,      N'RamoId'),
 (23, N'PF',   N'Programa Fondo',                   5, N'cat_programafondo',               N'RamoId',          N'RA',     N'ProgramaFondoId'),
 (24, N'RI',   N'Rubro de Ingresos',                3, N'cat_rubroingresos',               NULL,               NULL,      NULL),
 (25, N'CP',   N'Ciclo Presupuestal',               4, NULL,                               NULL,               NULL,      NULL),
 (26, N'DM',   N'Dígito de Ministración',           1, N'cat_digitosministracion',         NULL,               NULL,      N'DigitoMinistracionId');

-- 2025: 56 caracteres
IF NOT EXISTS (SELECT 1 FROM dbo.cat_estructuraclave WHERE Anio = 2025)
    INSERT INTO dbo.cat_estructuraclave (Anio, Orden, Abreviatura, Nombre, Longitud, TablaCatalogo, ColumnaPadre, SegmentoPadre, ColumnaFK)
    SELECT 2025, Orden, Abrev, Nombre, Longitud, Tabla, ColPadre, SegPadre, ColFK FROM @base;

-- 2026: 58 caracteres. Único cambio: PF (Programa Fondo) pasa de 5 a 7 (formato C001-00)
IF NOT EXISTS (SELECT 1 FROM dbo.cat_estructuraclave WHERE Anio = 2026)
    INSERT INTO dbo.cat_estructuraclave (Anio, Orden, Abreviatura, Nombre, Longitud, TablaCatalogo, ColumnaPadre, SegmentoPadre, ColumnaFK)
    SELECT 2026, Orden, Abrev, Nombre, CASE WHEN Abrev = N'PF' THEN 7 ELSE Longitud END, Tabla, ColPadre, SegPadre, ColFK FROM @base;
GO

/* ---------- 2. Vista con la posición de cada segmento ---------- */
CREATE OR ALTER VIEW dbo.vw_estructuraclave
AS
SELECT e.Id, e.Anio, e.Orden, e.Abreviatura, e.Nombre, e.Longitud,
       SUM(e.Longitud) OVER (PARTITION BY e.Anio ORDER BY e.Orden ROWS UNBOUNDED PRECEDING) - e.Longitud + 1 AS Posicion,
       SUM(e.Longitud) OVER (PARTITION BY e.Anio) AS LongitudClave,
       e.TablaCatalogo, e.ColumnaClave, e.ColumnaPadre, e.SegmentoPadre, e.ColumnaFK
FROM dbo.cat_estructuraclave e
WHERE e.Activo = 1;
GO

/* ---------- 3. Valor de cada segmento de cada clave ---------- */
IF OBJECT_ID(N'dbo.presupuesto_segmentos', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.[presupuesto_segmentos] (
        [Id]                         INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_presupuesto_segmentos] PRIMARY KEY,
        [PresupuestoCalendarizadoId] INT           NOT NULL,
        [Orden]                      INT           NOT NULL,
        [Abreviatura]                NVARCHAR(10)  NOT NULL,
        [Valor]                      NVARCHAR(20)  NOT NULL,
        [TablaCatalogo]              NVARCHAR(128) NULL,
        [CatalogoId]                 INT           NULL,   -- NULL = el valor no existe en su catálogo (o no tiene catálogo)
        CONSTRAINT [FK_presupuesto_segmentos_presupuesto] FOREIGN KEY ([PresupuestoCalendarizadoId])
            REFERENCES dbo.[presupuestocalendarizado] ([Id]) ON DELETE CASCADE
    );
    CREATE UNIQUE INDEX [UX_presupuesto_segmentos] ON dbo.[presupuesto_segmentos] ([PresupuestoCalendarizadoId], [Orden]);
    CREATE INDEX [IX_presupuesto_segmentos_valor] ON dbo.[presupuesto_segmentos] ([Abreviatura], [Valor]) INCLUDE ([PresupuestoCalendarizadoId]);
END
GO

/* ---------- 4. presupuestocalendarizado: ejercicio y carga de origen ---------- */
IF COL_LENGTH(N'dbo.presupuestocalendarizado', N'Ejercicio') IS NULL
    ALTER TABLE dbo.[presupuestocalendarizado] ADD [Ejercicio] INT NULL;
IF COL_LENGTH(N'dbo.presupuestocalendarizado', N'CargaId') IS NULL
    ALTER TABLE dbo.[presupuestocalendarizado] ADD [CargaId] INT NULL;
GO
-- Una clave no se repite dentro del mismo ejercicio
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_presupuestocalendarizado_Ejercicio_Clave')
    CREATE UNIQUE INDEX [UX_presupuestocalendarizado_Ejercicio_Clave]
        ON dbo.[presupuestocalendarizado] ([Ejercicio], [ClavePresupuestal])
        WHERE [Ejercicio] IS NOT NULL;
GO

/* ---------- 5. Historial de cargas ---------- */
IF COL_LENGTH(N'dbo.tblp_pre_historialcargamasiva', N'archivo') IS NULL
    ALTER TABLE dbo.[tblp_pre_historialcargamasiva] ADD
        [archivo]             NVARCHAR(260) NULL,   -- nombre original del Excel
        [rutaarchivo]         NVARCHAR(500) NULL,   -- ruta relativa donde se guardó
        [totalclaves]         INT           NULL,
        [totalliberado]       DECIMAL(18,2) NULL,
        [totalnoliberado]     DECIMAL(18,2) NULL,
        [segmentossincatalogo] INT          NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_presupuestocalendarizado_carga')
    ALTER TABLE dbo.[presupuestocalendarizado] WITH NOCHECK
        ADD CONSTRAINT [FK_presupuestocalendarizado_carga] FOREIGN KEY ([CargaId])
        REFERENCES dbo.[tblp_pre_historialcargamasiva] ([id]);
GO

/* ---------- 6. Organismo en la configuración (para buscar la UR en cat_ur) ---------- */
IF OBJECT_ID(N'dbo.tblc_SIAP_Configuracion', N'U') IS NOT NULL
    UPDATE dbo.tblc_SIAP_Configuracion
    SET Clave = N'21111206'          -- Secretaría de Infraestructura en cat_orgpub
    WHERE Clave IS NULL OR Clave = N'';
GO

/* ---------- Verificación ---------- */
SELECT Anio, COUNT(*) AS Segmentos, MAX(LongitudClave) AS LongitudClave
FROM dbo.vw_estructuraclave
GROUP BY Anio
ORDER BY Anio;
GO
