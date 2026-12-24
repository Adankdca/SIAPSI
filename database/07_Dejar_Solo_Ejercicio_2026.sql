/* =====================================================================================
   SIAP · 07 · Dejar en la base solo el ejercicio 2026 (borrar todo lo de años anteriores)
   -------------------------------------------------------------------------------------
   El sistema arranca en 2026. Este script borra los datos de movimientos y presupuesto
   que NO son del ejercicio 2026:
     - presupuestocalendarizado    claves con Ejercicio distinto de 2026 o sin ejercicio
       (y sus segmentos, en cascada)
     - adecuacionmovimientos       movimientos de esas claves o cuya clave no está en 2026
     - adecuaciones                oficios que se quedan sin movimientos
     - ministraciones              Anio distinto de 2026 o ligadas a claves que se borran
     - cancelaciones_ministraciones de esas ministraciones
     - gastos                      ligados a claves que se borran
     - apartados_presupuesto       cuya clave no está en el presupuesto 2026
     - ingresos_presupuesto        de años de gasto distintos de 26
     - tblp_pre_historialcargamasiva cargas de otros años
     - cat_estructuraclave         estructura de claves de años anteriores a 2026

   NO toca: catálogos (cat_*), usuarios, firmantes, bitácora, ni nada del ejercicio 2026.
   Configuración: si no existe el registro de 2026 en tblc_SIAP_Configuracion, el más
   reciente pasa a 2026 (los de otros años se dejan; tienen titular y firmas de su año).

   Uso: ejecutar con @Confirmar = 0 (solo muestra cuántos registros borraría);
        revisar; cambiar a 1 y ejecutar. Todo va en una transacción.
   Recomendado: respaldar SIAP_DB antes.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Anio      INT = 2026;
DECLARE @Confirmar BIT = 0;     -- 0 = solo revisar, 1 = borrar
DECLARE @AnioTxt   NVARCHAR(4) = CAST(@Anio AS NVARCHAR(4));

-------------------------------------------------------------------------- 1. Qué se va a borrar
IF OBJECT_ID('tempdb..#claves_borrar') IS NOT NULL DROP TABLE #claves_borrar;
SELECT Id, ClavePresupuestal
INTO #claves_borrar
FROM dbo.presupuestocalendarizado
WHERE Ejercicio IS NULL OR Ejercicio <> @Anio;

IF OBJECT_ID('tempdb..#min_borrar') IS NOT NULL DROP TABLE #min_borrar;
SELECT m.Id
INTO #min_borrar
FROM dbo.ministraciones m
WHERE m.Anio <> @Anio
   OR m.PresupuestoCalendarizadoId IN (SELECT Id FROM #claves_borrar);

IF OBJECT_ID('tempdb..#mov_borrar') IS NOT NULL DROP TABLE #mov_borrar;
SELECT am.Id, am.AdecuacionId
INTO #mov_borrar
FROM dbo.adecuacionmovimientos am
WHERE am.PresupuestoCalendarizadoId IN (SELECT Id FROM #claves_borrar)
   OR NOT EXISTS (SELECT 1 FROM dbo.presupuestocalendarizado p
                  WHERE p.Ejercicio = @Anio AND p.ClavePresupuestal = am.ClavePresupuestal);

DECLARE @IdAG INT = (SELECT TOP 1 Id FROM dbo.cat_aniogasto WHERE Clave = RIGHT(CAST(@Anio AS VARCHAR(4)), 2));

SELECT 'Claves de presupuesto (no 2026)'        AS Tabla, COUNT(*) AS ABorrar FROM #claves_borrar
UNION ALL SELECT 'Segmentos de esas claves', COUNT(*) FROM dbo.presupuesto_segmentos WHERE PresupuestoCalendarizadoId IN (SELECT Id FROM #claves_borrar)
UNION ALL SELECT 'Movimientos de adecuación', COUNT(*) FROM #mov_borrar
UNION ALL SELECT 'Adecuaciones que quedan vacías', COUNT(*) FROM dbo.adecuaciones a
          WHERE NOT EXISTS (SELECT 1 FROM dbo.adecuacionmovimientos am
                            WHERE am.AdecuacionId = a.Id AND am.Id NOT IN (SELECT Id FROM #mov_borrar))
UNION ALL SELECT 'Ministraciones', COUNT(*) FROM #min_borrar
UNION ALL SELECT 'Cancelaciones de ministración', COUNT(*) FROM dbo.cancelaciones_ministraciones WHERE MinistracionId IN (SELECT Id FROM #min_borrar)
UNION ALL SELECT 'Gastos', COUNT(*) FROM dbo.gastos WHERE PresupuestoCalendarizadoId IN (SELECT Id FROM #claves_borrar)
UNION ALL SELECT 'Apartados', COUNT(*) FROM dbo.apartados_presupuesto a
          WHERE NOT EXISTS (SELECT 1 FROM dbo.presupuestocalendarizado p WHERE p.Ejercicio = @Anio AND p.ClavePresupuestal = a.ClavePresupuestal)
UNION ALL SELECT 'Ingresos (año de gasto distinto de 26)', COUNT(*) FROM dbo.ingresos_presupuesto
          WHERE AnioGastoId IS NULL OR @IdAG IS NULL OR AnioGastoId <> @IdAG
UNION ALL SELECT 'Historial de cargas (otros años)', COUNT(*) FROM dbo.tblp_pre_historialcargamasiva WHERE ISNULL(anio, '') <> CAST(@Anio AS VARCHAR(4))
UNION ALL SELECT 'Estructura de clave (años anteriores)', COUNT(*) FROM dbo.cat_estructuraclave WHERE Anio < @Anio;

-- Lo que se queda
SELECT @Anio AS Ejercicio,
       (SELECT COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio) AS ClavesQueSeQuedan,
       (SELECT ISNULL(SUM(Aprobado), 0) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio) AS AprobadoQueSeQueda;

IF @Confirmar = 0
BEGIN
    PRINT N'REVISIÓN: no se borró nada. Revise los conteos, cambie @Confirmar a 1 y vuelva a ejecutar.';
    RETURN;
END

-------------------------------------------------------------------------- 2. Borrar (hijos antes que padres)
BEGIN TRANSACTION;

    DELETE FROM dbo.cancelaciones_ministraciones WHERE MinistracionId IN (SELECT Id FROM #min_borrar);
    PRINT CONCAT(N'Cancelaciones de ministración: ', @@ROWCOUNT);

    DELETE FROM dbo.ministraciones WHERE Id IN (SELECT Id FROM #min_borrar);
    PRINT CONCAT(N'Ministraciones: ', @@ROWCOUNT);

    DELETE FROM dbo.gastos WHERE PresupuestoCalendarizadoId IN (SELECT Id FROM #claves_borrar);
    PRINT CONCAT(N'Gastos: ', @@ROWCOUNT);

    DELETE FROM dbo.adecuacionmovimientos WHERE Id IN (SELECT Id FROM #mov_borrar);
    PRINT CONCAT(N'Movimientos de adecuación: ', @@ROWCOUNT);

    DELETE a FROM dbo.adecuaciones a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.adecuacionmovimientos am WHERE am.AdecuacionId = a.Id);
    PRINT CONCAT(N'Adecuaciones: ', @@ROWCOUNT);

    DELETE a FROM dbo.apartados_presupuesto a
    WHERE NOT EXISTS (SELECT 1 FROM dbo.presupuestocalendarizado p WHERE p.Ejercicio = @Anio AND p.ClavePresupuestal = a.ClavePresupuestal);
    PRINT CONCAT(N'Apartados: ', @@ROWCOUNT);

    DELETE FROM dbo.ingresos_presupuesto
    WHERE AnioGastoId IS NULL OR @IdAG IS NULL OR AnioGastoId <> @IdAG;
    PRINT CONCAT(N'Ingresos: ', @@ROWCOUNT);

    DELETE FROM dbo.presupuesto_segmentos WHERE PresupuestoCalendarizadoId IN (SELECT Id FROM #claves_borrar);
    DELETE FROM dbo.presupuestocalendarizado WHERE Id IN (SELECT Id FROM #claves_borrar);
    PRINT CONCAT(N'Claves de presupuesto: ', @@ROWCOUNT);

    DELETE h FROM dbo.tblp_pre_historialcargamasiva h
    WHERE ISNULL(h.anio, '') <> CAST(@Anio AS VARCHAR(4))
      AND NOT EXISTS (SELECT 1 FROM dbo.presupuestocalendarizado p WHERE p.CargaId = h.id);
    PRINT CONCAT(N'Historial de cargas: ', @@ROWCOUNT);

    DELETE FROM dbo.cat_estructuraclave WHERE Anio < @Anio;
    PRINT CONCAT(N'Estructura de clave de años anteriores: ', @@ROWCOUNT);

    IF OBJECT_ID(N'dbo.tblc_SIAP_Configuracion', N'U') IS NOT NULL
       AND COL_LENGTH(N'dbo.tblc_SIAP_Configuracion', N'Anio_ejercicio') IS NOT NULL
        EXEC sp_executesql N'
            IF NOT EXISTS (SELECT 1 FROM dbo.tblc_SIAP_Configuracion WHERE Anio_ejercicio = @a)
                UPDATE c SET c.Anio_ejercicio = @a
                FROM dbo.tblc_SIAP_Configuracion c
                WHERE c.Anio_ejercicio = (SELECT MAX(Anio_ejercicio) FROM dbo.tblc_SIAP_Configuracion);',
             N'@a NVARCHAR(4)', @a = @AnioTxt;

COMMIT TRANSACTION;

-------------------------------------------------------------------------- 3. Contadores de Id al máximo que quedó
DECLARE @t SYSNAME, @col SYSNAME, @sql NVARCHAR(400), @max INT;
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT t, c FROM (VALUES
        (N'cancelaciones_ministraciones', N'Id'), (N'ministraciones', N'Id'), (N'gastos', N'Id'),
        (N'adecuacionmovimientos', N'Id'), (N'adecuaciones', N'Id'), (N'apartados_presupuesto', N'Id'),
        (N'ingresos_presupuesto', N'Id'), (N'presupuesto_segmentos', N'Id'),
        (N'presupuestocalendarizado', N'Id'), (N'tblp_pre_historialcargamasiva', N'id')) v(t, c);
OPEN cur;
FETCH NEXT FROM cur INTO @t, @col;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID(N'dbo.' + QUOTENAME(@t), N'U') IS NOT NULL
    BEGIN
        SET @sql = N'SELECT @m = ISNULL(MAX(' + QUOTENAME(@col) + N'), 0) FROM dbo.' + QUOTENAME(@t);
        EXEC sp_executesql @sql, N'@m INT OUTPUT', @m = @max OUTPUT;
        SET @sql = N'DBCC CHECKIDENT (''dbo.' + @t + N''', RESEED, ' + CAST(@max AS NVARCHAR(12)) + N') WITH NO_INFOMSGS';
        EXEC (@sql);
    END
    FETCH NEXT FROM cur INTO @t, @col;
END
CLOSE cur; DEALLOCATE cur;

PRINT CONCAT(N'Listo. La base quedó solo con el ejercicio ', @Anio, N'.');

SELECT (SELECT COUNT(*) FROM dbo.presupuestocalendarizado) AS ClavesEnBase,
       (SELECT COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio) AS Claves2026,
       (SELECT COUNT(*) FROM dbo.adecuaciones) AS Adecuaciones,
       (SELECT COUNT(*) FROM dbo.ministraciones) AS Ministraciones;
