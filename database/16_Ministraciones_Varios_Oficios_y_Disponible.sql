/* =====================================================================================
   SIAP · 16 · Ministraciones con varios oficios + Disponible por mes
   -------------------------------------------------------------------------------------
   Compatible con SQL Server 2012. Se puede ejecutar más de una vez (no duplica nada).
   Se ejecuta sobre SIAP_DB (línea USE de abajo) y se detiene si la base no es la de SIAP
   o si todavía no se ejecutó el script 15.

   1. Una ministración puede venir de VARIOS oficios (p. ej. 202606-MM02859: una clave con el
      oficio SF/SUBE/0805/2026 y otra con el SF/SUBE/1421/2026). El oficio ahora se guarda en
      cada clave (ministracion_clave.FuenteTipo, CargaId, OficioId, NumOficio).
      En el encabezado (ministracion) FuenteTipo queda:
        INICIAL / ADECUACION  si toda la ministración es de un solo oficio
        VARIOS                si es de dos o más (NumOficio guarda la lista)
      Las ministraciones ya capturadas se copian del encabezado a sus claves (no cambia nada).

   2. Vistas para el calendario de la clave:
        vw_ministrado_clave_mes  ahora también trae MinistradoBruto y Cancelado
                                 (Ministrado sigue siendo lo neto: bruto − cancelado)
        vw_ejercido_clave_mes    Comprometido, Gasto y Pagado por clave y mes.
                                 Por ahora sale vacía (no hay módulo de gastos todavía);
                                 cuando se haga el módulo de gastos se cambia solo esta vista.
        vw_disponible_clave_mes  por clave y mes:
                                 Disponible = Ministrado − (Cancelado de ministración + Gastos)
   ===================================================================================== */
USE [SIAP_DB];   -- si en tu servidor la base se llama distinto, cambia este nombre
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
-- Seguridad: si esta no es la base de SIAP o falta el script 15, no se ejecuta nada de lo que sigue
IF OBJECT_ID(N'dbo.presupuestocalendarizado', N'U') IS NULL OR OBJECT_ID(N'dbo.ministracion_clave', N'U') IS NULL
BEGIN
    DECLARE @db NVARCHAR(128) = DB_NAME();
    RAISERROR(N'La base actual (%s) no es la de SIAP o le falta el script 15 (tablas de ministración). No se ejecutó nada.', 16, 1, @db);
    SET NOEXEC ON;
END
GO

-------------------------------------------------------------------------- 1. Encabezado: puede ser de varios oficios
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ministracion_Fuente')
    ALTER TABLE dbo.ministracion DROP CONSTRAINT CK_ministracion_Fuente;
GO
-- NULL = borrador al que todavía no se le eligió oficio
ALTER TABLE dbo.ministracion ALTER COLUMN FuenteTipo NVARCHAR(12) NULL;
ALTER TABLE dbo.ministracion ALTER COLUMN NumOficio NVARCHAR(500) NULL;
GO
ALTER TABLE dbo.ministracion ADD CONSTRAINT CK_ministracion_Fuente CHECK (FuenteTipo IN (N'INICIAL', N'ADECUACION', N'VARIOS'));
GO

-------------------------------------------------------------------------- 2. El oficio de cada clave
IF COL_LENGTH(N'dbo.ministracion_clave', N'FuenteTipo') IS NULL
    ALTER TABLE dbo.ministracion_clave ADD FuenteTipo NVARCHAR(12) NULL;
IF COL_LENGTH(N'dbo.ministracion_clave', N'CargaId') IS NULL
    ALTER TABLE dbo.ministracion_clave ADD CargaId INT NULL;
IF COL_LENGTH(N'dbo.ministracion_clave', N'OficioId') IS NULL
    ALTER TABLE dbo.ministracion_clave ADD OficioId INT NULL;
IF COL_LENGTH(N'dbo.ministracion_clave', N'NumOficio') IS NULL
    ALTER TABLE dbo.ministracion_clave ADD NumOficio NVARCHAR(100) NULL;
GO
-- Las ya capturadas: el oficio del encabezado pasa a sus claves
UPDATE c SET FuenteTipo = m.FuenteTipo, CargaId = m.CargaId, OficioId = m.OficioId, NumOficio = LEFT(m.NumOficio, 100)
FROM dbo.ministracion_clave c
JOIN dbo.ministracion m ON m.Id = c.MinistracionId
WHERE c.FuenteTipo IS NULL AND m.FuenteTipo IN (N'INICIAL', N'ADECUACION');
PRINT CONCAT(N'Oficio copiado a ', @@ROWCOUNT, N' clave(s) ya ministrada(s).');
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ministracion_clave_Fuente')
    ALTER TABLE dbo.ministracion_clave ADD CONSTRAINT CK_ministracion_clave_Fuente CHECK (FuenteTipo IN (N'INICIAL', N'ADECUACION'));
IF OBJECT_ID(N'dbo.oficios_adecuacion', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_ministracion_clave_oficio')
    ALTER TABLE dbo.ministracion_clave ADD CONSTRAINT FK_ministracion_clave_oficio FOREIGN KEY (OficioId) REFERENCES dbo.oficios_adecuacion (Id);
GO
-- Una clave puede recibir en el mismo volante de dos oficios (una fila por oficio)
IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UX_ministracion_clave')
    ALTER TABLE dbo.ministracion_clave DROP CONSTRAINT UX_ministracion_clave;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ministracion_clave_oficio')
    CREATE UNIQUE INDEX UX_ministracion_clave_oficio ON dbo.ministracion_clave (MinistracionId, PresupuestoCalendarizadoId, FuenteTipo, CargaId, OficioId);
GO

-------------------------------------------------------------------------- 3. Vista: ministrado por clave y mes (con cancelado)
-- Cuentan las REGISTRADAS y las CANCELADAS (para ver lo cancelado). Ministrado = lo neto, como antes.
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

-------------------------------------------------------------------------- 4. Vista: comprometido, gasto y pagado por clave y mes
-- Todavía no hay módulo de gastos: la vista sale vacía y el calendario muestra ceros.
-- El módulo de gastos reemplaza SOLO esta vista (mismas columnas).
IF OBJECT_ID(N'dbo.vw_ejercido_clave_mes', N'V') IS NULL
    EXEC (N'CREATE VIEW dbo.vw_ejercido_clave_mes
AS
SELECT CAST(NULL AS INT) AS PresupuestoCalendarizadoId, CAST(NULL AS INT) AS Ejercicio, CAST(NULL AS TINYINT) AS Mes,
       CAST(0 AS DECIMAL(18,2)) AS Comprometido, CAST(0 AS DECIMAL(18,2)) AS Gasto, CAST(0 AS DECIMAL(18,2)) AS Pagado
WHERE 1 = 0;');
GO

-------------------------------------------------------------------------- 5. Vista: disponible por clave y mes
-- Disponible = Ministrado − (Cancelado de ministración + Gastos)
IF OBJECT_ID(N'dbo.vw_disponible_clave_mes', N'V') IS NOT NULL DROP VIEW dbo.vw_disponible_clave_mes;
GO
CREATE VIEW dbo.vw_disponible_clave_mes
AS
SELECT x.PresupuestoCalendarizadoId, x.Ejercicio, x.Mes,
       SUM(x.MinistradoBruto) AS Ministrado,
       SUM(x.Cancelado) AS Cancelado,
       SUM(x.Comprometido) AS Comprometido,
       SUM(x.Gasto) AS Gasto,
       SUM(x.Pagado) AS Pagado,
       SUM(x.MinistradoBruto) - (SUM(x.Cancelado) + SUM(x.Gasto)) AS Disponible
FROM (
    SELECT PresupuestoCalendarizadoId, Ejercicio, CAST(Mes AS TINYINT) AS Mes, MinistradoBruto, Cancelado,
           CAST(0 AS DECIMAL(18,2)) AS Comprometido, CAST(0 AS DECIMAL(18,2)) AS Gasto, CAST(0 AS DECIMAL(18,2)) AS Pagado
    FROM dbo.vw_ministrado_clave_mes
    UNION ALL
    SELECT PresupuestoCalendarizadoId, Ejercicio, CAST(Mes AS TINYINT), 0, 0, ISNULL(Comprometido, 0), ISNULL(Gasto, 0), ISNULL(Pagado, 0)
    FROM dbo.vw_ejercido_clave_mes
) x
GROUP BY x.PresupuestoCalendarizadoId, x.Ejercicio, x.Mes;
GO

-------------------------------------------------------------------------- 6. Comprobación
SELECT CASE WHEN COL_LENGTH(N'dbo.ministracion_clave', N'OficioId') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Oficio_por_clave,
       (SELECT COUNT(*) FROM dbo.ministracion_clave WHERE FuenteTipo IS NULL) AS Claves_sin_oficio,
       CASE WHEN OBJECT_ID(N'dbo.vw_ministrado_clave_mes', N'V') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Vista_ministrado,
       CASE WHEN OBJECT_ID(N'dbo.vw_ejercido_clave_mes', N'V') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Vista_ejercido,
       CASE WHEN OBJECT_ID(N'dbo.vw_disponible_clave_mes', N'V') IS NOT NULL THEN N'OK' ELSE N'FALTA' END AS Vista_disponible;
GO
SET NOEXEC OFF;
GO
