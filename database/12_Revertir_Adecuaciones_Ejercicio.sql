/* =====================================================================================
   SIAP · 12 · Revertir todas las adecuaciones de un ejercicio (para volver a probar)
   -------------------------------------------------------------------------------------
   Deja el presupuesto como estaba antes de subir adecuaciones, sin recargar el presupuesto inicial:
     1. Devuelve a cada clave lo que aplicaron las adecuaciones (meses, por liberar, liberado,
        aumentos y disminuciones), según el kardex (presupuesto_afectaciones).
     2. Borra el kardex, las adecuaciones con sus movimientos y calendarios, y los oficios del ejercicio.
     3. Borra las claves que crearon las adecuaciones (aprobado 0), con sus segmentos, si nada más las usa.
     4. Comprueba que cada clave quede igual al presupuesto inicial.

   CÓMO USARLO
     - Primero con @Ejecutar = 0: solo muestra lo que haría y no cambia nada.
     - Luego con @Ejecutar = 1. Todo va en una transacción: si algo falla, no se cambia nada.
     - Se detiene sin tocar nada si alguna clave afectada ya tiene ministraciones o gastos.
   No borra la bitácora ni los PDF guardados en Uploads\Oficios\Adecuaciones (se pueden borrar a mano).
   SOLO PARA PRUEBAS: en producción una adecuación registrada se revierte con otra adecuación.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Ejercicio INT = 2026;
DECLARE @Ejecutar  BIT = 0;          -- 0 = solo mostrar; 1 = revertir y borrar
DECLARE @BorrarOficios BIT = 1;      -- 1 = también los oficios de autorización del ejercicio

------------------------------------------------------------------- Qué hay
IF OBJECT_ID('tempdb..#adec') IS NOT NULL DROP TABLE #adec;
SELECT a.Id INTO #adec FROM dbo.adecuaciones a WHERE a.Ejercicio = @Ejercicio;

IF OBJECT_ID('tempdb..#delta') IS NOT NULL DROP TABLE #delta;
SELECT f.PresupuestoCalendarizadoId AS Pid,
       SUM(f.PorLiberar) AS PorLiberar, SUM(f.Enero) AS Enero, SUM(f.Febrero) AS Febrero, SUM(f.Marzo) AS Marzo, SUM(f.Abril) AS Abril,
       SUM(f.Mayo) AS Mayo, SUM(f.Junio) AS Junio, SUM(f.Julio) AS Julio, SUM(f.Agosto) AS Agosto, SUM(f.Septiembre) AS Septiembre,
       SUM(f.Octubre) AS Octubre, SUM(f.Noviembre) AS Noviembre, SUM(f.Diciembre) AS Diciembre,
       SUM(f.Enero + f.Febrero + f.Marzo + f.Abril + f.Mayo + f.Junio + f.Julio + f.Agosto + f.Septiembre + f.Octubre + f.Noviembre + f.Diciembre) AS Liberado,
       SUM(f.Aumentos) AS Aumentos, SUM(f.Disminuciones) AS Disminuciones
INTO #delta
FROM dbo.presupuesto_afectaciones f
WHERE f.AdecuacionId IN (SELECT Id FROM #adec) AND f.Estado = N'APLICADO'
GROUP BY f.PresupuestoCalendarizadoId;

-- Claves que dieron de alta las adecuaciones
IF OBJECT_ID('tempdb..#nuevas') IS NOT NULL DROP TABLE #nuevas;
SELECT DISTINCT m.PresupuestoCalendarizadoId AS Pid
INTO #nuevas
FROM dbo.adecuacionmovimientos m
JOIN dbo.presupuestocalendarizado p ON p.Id = m.PresupuestoCalendarizadoId
WHERE m.AdecuacionId IN (SELECT Id FROM #adec) AND m.EsClaveNueva = 1 AND ISNULL(p.Aprobado, 0) = 0;

-- Claves afectadas que ya usa otra tabla (ministraciones, gastos...): si hay, no se toca nada
IF OBJECT_ID('tempdb..#usadas') IS NOT NULL DROP TABLE #usadas;
CREATE TABLE #usadas (Tabla SYSNAME, Pid INT);
DECLARE @sql NVARCHAR(MAX) = N'';
SELECT @sql = @sql + N'INSERT #usadas SELECT N''' + t.name + N''', x.[' + c.name + N'] FROM dbo.[' + t.name + N'] x WHERE x.[' + c.name +
              N'] IN (SELECT Pid FROM #delta UNION SELECT Pid FROM #nuevas);' + CHAR(10)
FROM sys.foreign_key_columns fc
JOIN sys.tables t ON t.object_id = fc.parent_object_id
JOIN sys.columns c ON c.object_id = fc.parent_object_id AND c.column_id = fc.parent_column_id
WHERE fc.referenced_object_id = OBJECT_ID(N'dbo.presupuestocalendarizado')
  AND t.name NOT IN (N'presupuesto_segmentos', N'presupuesto_afectaciones', N'adecuacionmovimientos');
EXEC sp_executesql @sql;

SELECT N'Adecuaciones del ejercicio' AS Concepto, COUNT(*) AS Cantidad FROM #adec
UNION ALL SELECT N'   · ' + e.Nombre, COUNT(a.Id) FROM dbo.cat_adecuacion_estatus e LEFT JOIN dbo.adecuaciones a ON a.EstatusId = e.Id AND a.Id IN (SELECT Id FROM #adec) GROUP BY e.Id, e.Nombre
UNION ALL SELECT N'Claves a las que se les devuelve importe', COUNT(*) FROM #delta
UNION ALL SELECT N'Claves nuevas que se borran', COUNT(*) FROM #nuevas
UNION ALL SELECT N'Registros del kardex', COUNT(*) FROM dbo.presupuesto_afectaciones WHERE AdecuacionId IN (SELECT Id FROM #adec)
UNION ALL SELECT N'Oficios de autorización', COUNT(*) FROM dbo.oficios_adecuacion WHERE Ejercicio = @Ejercicio
UNION ALL SELECT N'Claves afectadas usadas en otras tablas (deben ser 0)', COUNT(DISTINCT Pid) FROM #usadas;

IF EXISTS (SELECT 1 FROM #usadas)
BEGIN
    SELECT u.Tabla, p.ClavePresupuestal FROM #usadas u JOIN dbo.presupuestocalendarizado p ON p.Id = u.Pid GROUP BY u.Tabla, p.ClavePresupuestal;
    RAISERROR(N'Hay claves afectadas con ministraciones u otros movimientos (ver la lista). No se cambió nada.', 16, 1);
    RETURN;
END

IF @Ejecutar = 0
BEGIN
    PRINT N'Vista previa: no se cambió nada. Para revertir, ponga @Ejecutar = 1 y vuelva a correr el script.';
    RETURN;
END

------------------------------------------------------------------- Revertir
BEGIN TRAN;

    UPDATE p SET
        p.PorLiberar = ISNULL(p.PorLiberar, 0) - d.PorLiberar,
        p.Enero = ISNULL(p.Enero, 0) - d.Enero, p.Febrero = ISNULL(p.Febrero, 0) - d.Febrero, p.Marzo = ISNULL(p.Marzo, 0) - d.Marzo,
        p.Abril = ISNULL(p.Abril, 0) - d.Abril, p.Mayo = ISNULL(p.Mayo, 0) - d.Mayo, p.Junio = ISNULL(p.Junio, 0) - d.Junio,
        p.Julio = ISNULL(p.Julio, 0) - d.Julio, p.Agosto = ISNULL(p.Agosto, 0) - d.Agosto, p.Septiembre = ISNULL(p.Septiembre, 0) - d.Septiembre,
        p.Octubre = ISNULL(p.Octubre, 0) - d.Octubre, p.Noviembre = ISNULL(p.Noviembre, 0) - d.Noviembre, p.Diciembre = ISNULL(p.Diciembre, 0) - d.Diciembre,
        p.Liberado = ISNULL(p.Liberado, 0) - d.Liberado,
        p.Aumentos = ISNULL(p.Aumentos, 0) - d.Aumentos,
        p.Disminuciones = ISNULL(p.Disminuciones, 0) - d.Disminuciones
    FROM dbo.presupuestocalendarizado p
    JOIN #delta d ON d.Pid = p.Id;

    DELETE FROM dbo.presupuesto_afectaciones WHERE AdecuacionId IN (SELECT Id FROM #adec);
    DELETE FROM dbo.adecuaciones WHERE Id IN (SELECT Id FROM #adec);            -- movimientos y calendarios en cascada
    DELETE FROM dbo.presupuestocalendarizado WHERE Id IN (SELECT Pid FROM #nuevas);   -- segmentos en cascada

    IF @BorrarOficios = 1
        DELETE o FROM dbo.oficios_adecuacion o
        WHERE o.Ejercicio = @Ejercicio AND NOT EXISTS (SELECT 1 FROM dbo.adecuaciones a WHERE a.OficioId = o.Id);

    -- Comprobación: cada clave debe quedar como en el presupuesto inicial
    DECLARE @mal INT = (
        SELECT COUNT(*) FROM dbo.presupuestocalendarizado p
        WHERE p.Ejercicio = @Ejercicio
          AND (   ABS(ISNULL(p.Aumentos, 0)) > 0.005 OR ABS(ISNULL(p.Disminuciones, 0)) > 0.005
               OR ABS(ISNULL(p.PorLiberar,0) + ISNULL(p.Enero,0) + ISNULL(p.Febrero,0) + ISNULL(p.Marzo,0) + ISNULL(p.Abril,0) + ISNULL(p.Mayo,0) + ISNULL(p.Junio,0)
                      + ISNULL(p.Julio,0) + ISNULL(p.Agosto,0) + ISNULL(p.Septiembre,0) + ISNULL(p.Octubre,0) + ISNULL(p.Noviembre,0) + ISNULL(p.Diciembre,0)
                      - ISNULL(p.Aprobado,0)) > 0.005
               OR p.PorLiberar < 0 OR p.Enero < 0 OR p.Febrero < 0 OR p.Marzo < 0 OR p.Abril < 0 OR p.Mayo < 0 OR p.Junio < 0
               OR p.Julio < 0 OR p.Agosto < 0 OR p.Septiembre < 0 OR p.Octubre < 0 OR p.Noviembre < 0 OR p.Diciembre < 0));
    IF @mal > 0
    BEGIN
        ROLLBACK;
        RAISERROR(N'%d clave(s) no quedarían como el presupuesto inicial. Se deshizo todo; mande el resultado de 11_Verificar_Adecuaciones.sql.', 16, 1, @mal);
        RETURN;
    END

COMMIT;

-- Si ya no quedan adecuaciones de ningún ejercicio, los Id vuelven a empezar en 1.
-- Solo en tablas que ya tuvieron registros (last_value no nulo): en una tabla nunca usada, RESEED 0 daría Id 0.
IF NOT EXISTS (SELECT 1 FROM dbo.presupuesto_afectaciones)
   AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.presupuesto_afectaciones') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.presupuesto_afectaciones', RESEED, 0) WITH NO_INFOMSGS;
IF NOT EXISTS (SELECT 1 FROM dbo.adecuacion_calendario)
   AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.adecuacion_calendario') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.adecuacion_calendario', RESEED, 0) WITH NO_INFOMSGS;
IF NOT EXISTS (SELECT 1 FROM dbo.adecuacionmovimientos)
   AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.adecuacionmovimientos') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.adecuacionmovimientos', RESEED, 0) WITH NO_INFOMSGS;
IF NOT EXISTS (SELECT 1 FROM dbo.adecuaciones)
   AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.adecuaciones') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.adecuaciones', RESEED, 0) WITH NO_INFOMSGS;
IF NOT EXISTS (SELECT 1 FROM dbo.oficios_adecuacion)
   AND EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.oficios_adecuacion') AND last_value IS NOT NULL)
    DBCC CHECKIDENT ('dbo.oficios_adecuacion', RESEED, 0) WITH NO_INFOMSGS;

SELECT N'Listo: adecuaciones revertidas' AS Resultado,
       (SELECT COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Ejercicio) AS Claves,
       (SELECT SUM(ISNULL(Aprobado, 0)) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Ejercicio) AS Aprobado,
       (SELECT SUM(ISNULL(Aprobado, 0) + ISNULL(Aumentos, 0) - ISNULL(Disminuciones, 0)) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Ejercicio) AS Modificado;
PRINT N'Corra 11_Verificar_Adecuaciones.sql: todo debe salir OK y los estatus en 0.';
