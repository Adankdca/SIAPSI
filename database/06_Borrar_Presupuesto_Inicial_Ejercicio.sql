/* =====================================================================================
   SIAP · 06 · Borrar el presupuesto inicial de UN ejercicio para volver a cargarlo
   -------------------------------------------------------------------------------------
   Borra SOLO lo que dejó la carga del presupuesto inicial del año indicado:
     - presupuesto_segmentos      (segmentos de cada clave del año)
     - presupuestocalendarizado   (claves del año: Ejercicio = @Anio)
     - tblp_pre_historialcargamasiva (historial de cargas de ese año)
   NO toca catálogos, configuración, usuarios, cat_estructuraclave ni otros años.

   Seguridad:
     - Si alguna clave del año ya tiene adecuaciones, ministraciones, gastos o apartados,
       el script se DETIENE y no borra nada (esos movimientos se perderían).
     - Con @Confirmar = 0 solo muestra lo que borraría. Ponga 1 para borrar.
     - Todo va en una transacción: si algo falla no se borra nada.

   Después de ejecutarlo:
     - La carpeta  ~/Uploads/PresupuestoInicial/<año>  conserva los Excel ya cargados;
       se pueden borrar a mano si ya no se quieren (el historial ya no los mostrará).
     - En el sistema, Menú > Presupuesto Inicial: volver a cargar el Excel.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Anio      INT = 2026;   -- ejercicio a borrar
DECLARE @Confirmar BIT = 0;      -- 0 = solo revisar, 1 = borrar

-------------------------------------------------------------------------- 1. Qué hay
DECLARE @Claves INT, @Segmentos INT, @Cargas INT;
SELECT @Claves = COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio;
SELECT @Segmentos = COUNT(*) FROM dbo.presupuesto_segmentos s
       JOIN dbo.presupuestocalendarizado p ON p.Id = s.PresupuestoCalendarizadoId
       WHERE p.Ejercicio = @Anio;
SELECT @Cargas = COUNT(*) FROM dbo.tblp_pre_historialcargamasiva WHERE anio = CAST(@Anio AS VARCHAR(4));

SELECT @Anio AS Ejercicio, @Claves AS ClavesABorrar, @Segmentos AS SegmentosABorrar, @Cargas AS CargasEnHistorial;

SELECT h.id, h.anio, h.oficionumeroinicial AS Oficio, h.archivo AS Archivo, h.fechacarga AS Fecha,
       h.totalclaves AS Claves, h.montototalaprobado AS Aprobado
FROM dbo.tblp_pre_historialcargamasiva h
WHERE h.anio = CAST(@Anio AS VARCHAR(4))
ORDER BY h.id;

-------------------------------------------------------------------------- 2. ¿Ya hay movimientos?
DECLARE @Adec INT = 0, @Mins INT = 0, @Gastos INT = 0, @Apart INT = 0;

SELECT @Adec = COUNT(*) FROM dbo.adecuacionmovimientos m
WHERE m.PresupuestoCalendarizadoId IN (SELECT Id FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio)
   OR m.ClavePresupuestal IN (SELECT ClavePresupuestal FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio);

SELECT @Mins = COUNT(*) FROM dbo.ministraciones m
WHERE m.PresupuestoCalendarizadoId IN (SELECT Id FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio);

SELECT @Gastos = COUNT(*) FROM dbo.gastos g
WHERE g.PresupuestoCalendarizadoId IN (SELECT Id FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio);

SELECT @Apart = COUNT(*) FROM dbo.apartados_presupuesto a
WHERE a.ClavePresupuestal IN (SELECT ClavePresupuestal FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio);

SELECT @Adec AS MovimientosAdecuacion, @Mins AS Ministraciones, @Gastos AS Gastos, @Apart AS Apartados;

IF (@Adec + @Mins + @Gastos + @Apart) > 0
BEGIN
    RAISERROR(N'El ejercicio %d ya tiene movimientos (adecuaciones, ministraciones, gastos o apartados). No se borró nada. Si de verdad hay que empezar de cero, use el script 03 de limpieza general.', 16, 1, @Anio);
    RETURN;
END

IF @Claves = 0 AND @Cargas = 0
BEGIN
    PRINT N'No hay presupuesto inicial cargado para ese ejercicio. Nada que borrar.';
    RETURN;
END

IF @Confirmar = 0
BEGIN
    PRINT N'REVISIÓN: no se borró nada. Cambie @Confirmar a 1 y vuelva a ejecutar para borrar.';
    RETURN;
END

-------------------------------------------------------------------------- 3. Borrar
BEGIN TRANSACTION;

    DELETE s
    FROM dbo.presupuesto_segmentos s
    JOIN dbo.presupuestocalendarizado p ON p.Id = s.PresupuestoCalendarizadoId
    WHERE p.Ejercicio = @Anio;
    PRINT CONCAT(N'Segmentos borrados: ', @@ROWCOUNT);

    DELETE FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio;
    PRINT CONCAT(N'Claves borradas: ', @@ROWCOUNT);

    DELETE h FROM dbo.tblp_pre_historialcargamasiva h
    WHERE h.anio = CAST(@Anio AS VARCHAR(4))
      AND NOT EXISTS (SELECT 1 FROM dbo.presupuestocalendarizado p WHERE p.CargaId = h.id);
    PRINT CONCAT(N'Cargas borradas del historial: ', @@ROWCOUNT);

COMMIT TRANSACTION;

-------------------------------------------------------------------------- 4. Reiniciar contadores si las tablas quedaron vacías
DECLARE @max INT;

SELECT @max = ISNULL(MAX(Id), 0) FROM dbo.presupuestocalendarizado;
DBCC CHECKIDENT (N'dbo.presupuestocalendarizado', RESEED, @max) WITH NO_INFOMSGS;

SELECT @max = ISNULL(MAX(Id), 0) FROM dbo.presupuesto_segmentos;
DBCC CHECKIDENT (N'dbo.presupuesto_segmentos', RESEED, @max) WITH NO_INFOMSGS;

SELECT @max = ISNULL(MAX(id), 0) FROM dbo.tblp_pre_historialcargamasiva;
DBCC CHECKIDENT (N'dbo.tblp_pre_historialcargamasiva', RESEED, @max) WITH NO_INFOMSGS;

PRINT CONCAT(N'Listo. El ejercicio ', @Anio, N' quedó sin presupuesto inicial; ya se puede volver a cargar.');

SELECT (SELECT COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @Anio) AS ClavesRestantes,
       (SELECT COUNT(*) FROM dbo.tblp_pre_historialcargamasiva WHERE anio = CAST(@Anio AS VARCHAR(4))) AS CargasRestantes;
