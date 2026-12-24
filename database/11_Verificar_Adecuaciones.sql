/* =====================================================================================
   SIAP · 11 · Verificación de adecuaciones (solo lectura, no cambia nada)
   Correrlo después del script 10 y después de cada prueba (guardar, trámite, registrar, cancelar).
   Todo debe salir OK (la 8 es solo informativa). Si algo sale REVISAR, la tabla de detalle de abajo dice
   qué clave o adecuación.
   ===================================================================================== */
SET NOCOUNT ON;
DECLARE @Ejercicio INT = 2026;
DECLARE @r TABLE (Num INT, Revision NVARCHAR(200), Resultado NVARCHAR(10), Detalle NVARCHAR(400));

-- Saldos de cada clave con lo pendiente de recibir
IF OBJECT_ID('tempdb..#c') IS NOT NULL DROP TABLE #c;
SELECT p.Id, p.ClavePresupuestal,
       ISNULL(p.Aprobado,0) AS Aprobado, ISNULL(p.Aumentos,0) AS Aumentos, ISNULL(p.Disminuciones,0) AS Disminuciones,
       ISNULL(p.PorLiberar,0) AS PorLiberar, ISNULL(p.Liberado,0) AS Liberado,
       ISNULL(p.Enero,0)+ISNULL(p.Febrero,0)+ISNULL(p.Marzo,0)+ISNULL(p.Abril,0)+ISNULL(p.Mayo,0)+ISNULL(p.Junio,0)+
       ISNULL(p.Julio,0)+ISNULL(p.Agosto,0)+ISNULL(p.Septiembre,0)+ISNULL(p.Octubre,0)+ISNULL(p.Noviembre,0)+ISNULL(p.Diciembre,0) AS Meses,
       -- Negativo: el por liberar o el ACUMULADO de enero a algún mes queda bajo cero (regla de saldo acumulado, como SIAHE)
       CASE WHEN ISNULL(p.PorLiberar,0) < 0 OR ac.MinAcum < -0.005 THEN 1 ELSE 0 END AS Negativo,
       -- Meses negativos cubiertos con meses anteriores (permitido con saldo acumulado; informativo)
       CASE WHEN p.Enero < 0 OR p.Febrero < 0 OR p.Marzo < 0 OR p.Abril < 0 OR p.Mayo < 0 OR p.Junio < 0 OR p.Julio < 0
                 OR p.Agosto < 0 OR p.Septiembre < 0 OR p.Octubre < 0 OR p.Noviembre < 0 OR p.Diciembre < 0 THEN 1 ELSE 0 END AS MesNegativo,
       ISNULL(a.AumAplicado,0) AS AumAplicado, ISNULL(a.DisAplicado,0) AS DisAplicado,
       ISNULL(a.Pendiente,0) AS Pendiente, ISNULL(a.AumPendiente,0) AS AumPendiente
INTO #c
FROM dbo.presupuestocalendarizado p
CROSS APPLY (SELECT MIN(v.Acum) AS MinAcum FROM (
                 SELECT SUM(x.Importe) OVER (ORDER BY x.Mes ROWS UNBOUNDED PRECEDING) AS Acum
                 FROM (VALUES (1, ISNULL(p.Enero,0)), (2, ISNULL(p.Febrero,0)), (3, ISNULL(p.Marzo,0)), (4, ISNULL(p.Abril,0)), (5, ISNULL(p.Mayo,0)),
                              (6, ISNULL(p.Junio,0)), (7, ISNULL(p.Julio,0)), (8, ISNULL(p.Agosto,0)), (9, ISNULL(p.Septiembre,0)), (10, ISNULL(p.Octubre,0)),
                              (11, ISNULL(p.Noviembre,0)), (12, ISNULL(p.Diciembre,0))) x (Mes, Importe)) v) ac
OUTER APPLY (SELECT SUM(CASE WHEN f.Estado = N'APLICADO' THEN f.Aumentos END) AS AumAplicado,
                    SUM(CASE WHEN f.Estado = N'APLICADO' THEN f.Disminuciones END) AS DisAplicado,
                    SUM(CASE WHEN f.Estado = N'PENDIENTE' THEN f.PorLiberar+f.Enero+f.Febrero+f.Marzo+f.Abril+f.Mayo+f.Junio+f.Julio+f.Agosto+f.Septiembre+f.Octubre+f.Noviembre+f.Diciembre END) AS Pendiente,
                    SUM(CASE WHEN f.Estado = N'PENDIENTE' THEN f.Aumentos END) AS AumPendiente
             FROM dbo.presupuesto_afectaciones f WHERE f.PresupuestoCalendarizadoId = p.Id) a
WHERE p.Ejercicio = @Ejercicio;

DECLARE @n INT;
SELECT @n = COUNT(*) FROM #c WHERE Negativo = 1;
INSERT @r VALUES (1, N'Ninguna clave con el por liberar o el acumulado de meses en negativo', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' clave(s)');

SELECT @n = COUNT(*) FROM #c WHERE ABS(Liberado - Meses) > 0.005;
INSERT @r VALUES (2, N'Liberado = suma de enero a diciembre', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' clave(s)');

SELECT @n = COUNT(*) FROM #c WHERE ABS(Aumentos - AumAplicado) > 0.005 OR ABS(Disminuciones - DisAplicado) > 0.005;
INSERT @r VALUES (3, N'Aumentos y disminuciones = lo aplicado por adecuaciones', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' clave(s)');

SELECT @n = COUNT(*) FROM #c WHERE ABS((PorLiberar + Meses + Pendiente - AumPendiente) - (Aprobado + Aumentos - Disminuciones)) > 0.005;
INSERT @r VALUES (4, N'Por liberar + meses + por recibir = modificado', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' clave(s)');

SELECT @n = COUNT(*) FROM dbo.adecuaciones a
WHERE (a.EstatusId = 1 AND EXISTS (SELECT 1 FROM dbo.presupuesto_afectaciones f WHERE f.AdecuacionId = a.Id))
   OR (a.EstatusId = 2 AND EXISTS (SELECT 1 FROM dbo.presupuesto_afectaciones f WHERE f.AdecuacionId = a.Id AND (f.Etapa = N'POR_RECIBIR' AND f.Estado <> N'PENDIENTE' OR f.Etapa = N'APARTADO' AND f.Estado <> N'APLICADO')))
   OR (a.EstatusId = 3 AND EXISTS (SELECT 1 FROM dbo.presupuesto_afectaciones f WHERE f.AdecuacionId = a.Id AND f.Estado <> N'APLICADO'))
   OR (a.EstatusId = 4 AND EXISTS (SELECT 1 FROM dbo.presupuesto_afectaciones f WHERE f.AdecuacionId = a.Id AND f.Estado IN (N'APLICADO', N'PENDIENTE')));
INSERT @r VALUES (5, N'Las afectaciones corresponden al estatus de cada adecuación', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' adecuación(es)');

SELECT @n = COUNT(*) FROM dbo.adecuacionmovimientos m
WHERE m.OperacionId IS NOT NULL AND m.EsContraparte = 0
  AND ABS(ISNULL(m.MontoTotal,0) - ISNULL((SELECT SUM(CASE WHEN c.MesDe = 0 THEN c.ImporteMes ELSE c.ImporteMes * (c.MesAl - c.MesDe + 1) END)
                                           FROM dbo.adecuacion_calendario c WHERE c.MovimientoId = m.Id), 0)) > 0.005;
INSERT @r VALUES (6, N'El calendario de cada movimiento suma su importe', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' movimiento(s)');

SELECT @n = COUNT(*) FROM dbo.adecuaciones a WHERE a.TipoId IS NOT NULL AND a.EstatusId IN (2, 3)
  AND EXISTS (SELECT 1 FROM dbo.adecuacionmovimientos m WHERE m.AdecuacionId = a.Id AND m.EsContraparte = 0 AND m.PresupuestoCalendarizadoId IS NULL);
INSERT @r VALUES (7, N'Movimientos aplicados ligados a su clave', CASE WHEN @n = 0 THEN N'OK' ELSE N'REVISAR' END, CAST(@n AS NVARCHAR) + N' adecuación(es)');

SELECT @n = COUNT(*) FROM #c WHERE MesNegativo = 1 AND Negativo = 0;
INSERT @r VALUES (8, N'Informativo: claves con algún mes negativo cubierto con meses anteriores', N'INFO', CAST(@n AS NVARCHAR) + N' clave(s)');

SELECT Num, Revision, Resultado, Detalle FROM @r ORDER BY Num;

-- Resumen por estatus
SELECT e.Nombre AS Estatus, COUNT(a.Id) AS Adecuaciones, ISNULL(SUM(a.MontoTotal), 0) AS Monto
FROM dbo.cat_adecuacion_estatus e LEFT JOIN dbo.adecuaciones a ON a.EstatusId = e.Id AND a.Ejercicio = @Ejercicio
GROUP BY e.Id, e.Nombre ORDER BY e.Id;

-- Detalle de claves con diferencias (vacío si todo OK)
SELECT ClavePresupuestal, Aprobado, Aumentos, AumAplicado, Disminuciones, DisAplicado, PorLiberar, Meses, Liberado, Pendiente, AumPendiente, Negativo, MesNegativo
FROM #c
WHERE Negativo = 1 OR ABS(Liberado - Meses) > 0.005 OR ABS(Aumentos - AumAplicado) > 0.005 OR ABS(Disminuciones - DisAplicado) > 0.005
   OR ABS((PorLiberar + Meses + Pendiente - AumPendiente) - (Aprobado + Aumentos - Disminuciones)) > 0.005;
DROP TABLE #c;
