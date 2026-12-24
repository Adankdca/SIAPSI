/* =====================================================================================
   SIAP · 09 · Verificar que las entregas anteriores están instaladas (SOLO LECTURA)
   -------------------------------------------------------------------------------------
   No modifica nada. Ejecutar en SIAP_DB y revisar la tabla final:
     OK      = está bien
     FALTA   = falta instalar o ejecutar algo (la columna "Qué hacer" dice qué)
     AVISO   = funciona, pero conviene revisarlo
   ===================================================================================== */
SET NOCOUNT ON;

DECLARE @Anio INT = 2026;

IF OBJECT_ID('tempdb..#chk') IS NOT NULL DROP TABLE #chk;
CREATE TABLE #chk (Orden INT IDENTITY(1,1), Seccion NVARCHAR(60), Revision NVARCHAR(200),
                   Resultado NVARCHAR(10), Detalle NVARCHAR(400), QueHacer NVARCHAR(300));

DECLARE @n INT, @m INT, @x DECIMAL(18,2), @s NVARCHAR(400), @sql NVARCHAR(MAX);

-------------------------------------------------------------------------- 1. Configuración (script 02)
IF OBJECT_ID(N'dbo.tblc_SIAP_Configuracion', N'U') IS NULL
    INSERT #chk VALUES (N'1. Configuración', N'Tabla tblc_SIAP_Configuracion', N'FALTA', N'No existe', N'Ejecutar 02_Tablas_Configuracion.sql');
ELSE
BEGIN
    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.tblc_SIAP_Configuracion WHERE Anio_ejercicio = @a';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a NVARCHAR(4)', @n = @n OUTPUT, @a = N'2026';
    INSERT #chk VALUES (N'1. Configuración', N'Registro de configuración del ejercicio 2026',
        CASE WHEN @n > 0 THEN N'OK' ELSE N'FALTA' END, CONCAT(@n, N' registro(s)'),
        CASE WHEN @n > 0 THEN N'' ELSE N'Ejecutar 07_Dejar_Solo_Ejercicio_2026.sql (deja el registro en 2026)' END);
    SET @sql = N'SELECT @s = MAX(Clave) FROM dbo.tblc_SIAP_Configuracion';
    EXEC sp_executesql @sql, N'@s NVARCHAR(400) OUTPUT', @s = @s OUTPUT;
    INSERT #chk VALUES (N'1. Configuración', N'Clave del organismo (para buscar las UR)',
        CASE WHEN @s = N'21111206' THEN N'OK' WHEN ISNULL(@s, N'') = N'' THEN N'FALTA' ELSE N'AVISO' END,
        CONCAT(N'Clave = ', ISNULL(@s, N'(vacía)')),
        CASE WHEN ISNULL(@s, N'') = N'' THEN N'Ejecutar 04 (la pone en 21111206)' ELSE N'' END);
END
INSERT #chk VALUES (N'1. Configuración', N'Tabla tblc_SIAP_Firmantes',
    CASE WHEN OBJECT_ID(N'dbo.tblc_SIAP_Firmantes', N'U') IS NULL THEN N'FALTA' ELSE N'OK' END, N'',
    CASE WHEN OBJECT_ID(N'dbo.tblc_SIAP_Firmantes', N'U') IS NULL THEN N'Ejecutar 02_Tablas_Configuracion.sql' ELSE N'' END);

-------------------------------------------------------------------------- 2. Estructura de la clave (script 04)
IF OBJECT_ID(N'dbo.cat_estructuraclave', N'U') IS NULL OR OBJECT_ID(N'dbo.presupuesto_segmentos', N'U') IS NULL
    INSERT #chk VALUES (N'2. Estructura de clave', N'cat_estructuraclave y presupuesto_segmentos', N'FALTA', N'No existen', N'Ejecutar 04_Estructura_Clave_y_Presupuesto_Inicial.sql');
ELSE
BEGIN
    SELECT @n = COUNT(*), @m = SUM(Longitud) FROM dbo.cat_estructuraclave WHERE Anio = @Anio AND Activo = 1;
    INSERT #chk VALUES (N'2. Estructura de clave', N'Estructura 2026: 26 segmentos, 58 caracteres',
        CASE WHEN @n = 26 AND @m = 58 THEN N'OK' ELSE N'FALTA' END, CONCAT(@n, N' segmentos, ', ISNULL(@m, 0), N' caracteres'),
        CASE WHEN @n = 26 AND @m = 58 THEN N'' ELSE N'Ejecutar 04' END);
    SELECT @n = COUNT(*) FROM dbo.cat_estructuraclave WHERE Anio < @Anio;
    INSERT #chk VALUES (N'2. Estructura de clave', N'Sin estructura de años anteriores',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' segmentos de años anteriores'),
        CASE WHEN @n = 0 THEN N'' ELSE N'Ejecutar 07_Dejar_Solo_Ejercicio_2026.sql' END);
    INSERT #chk VALUES (N'2. Estructura de clave', N'Columnas Ejercicio y CargaId en presupuestocalendarizado',
        CASE WHEN COL_LENGTH(N'dbo.presupuestocalendarizado', N'Ejercicio') IS NOT NULL AND COL_LENGTH(N'dbo.presupuestocalendarizado', N'CargaId') IS NOT NULL THEN N'OK' ELSE N'FALTA' END,
        N'', CASE WHEN COL_LENGTH(N'dbo.presupuestocalendarizado', N'CargaId') IS NOT NULL THEN N'' ELSE N'Ejecutar 04' END);
    INSERT #chk VALUES (N'2. Estructura de clave', N'Columnas nuevas del historial de cargas (archivo, totales)',
        CASE WHEN COL_LENGTH(N'dbo.tblp_pre_historialcargamasiva', N'rutaarchivo') IS NOT NULL AND COL_LENGTH(N'dbo.tblp_pre_historialcargamasiva', N'totalclaves') IS NOT NULL THEN N'OK' ELSE N'FALTA' END,
        N'', CASE WHEN COL_LENGTH(N'dbo.tblp_pre_historialcargamasiva', N'totalclaves') IS NOT NULL THEN N'' ELSE N'Ejecutar 04' END);
END

-------------------------------------------------------------------------- 3. Presupuesto inicial 2026 y limpieza de 2025 (scripts 06/07)
IF COL_LENGTH(N'dbo.presupuestocalendarizado', N'Ejercicio') IS NOT NULL AND OBJECT_ID(N'dbo.presupuesto_segmentos', N'U') IS NOT NULL
BEGIN
    SET @sql = N'SELECT @n = COUNT(*), @x = ISNULL(SUM(Aprobado), 0) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @a';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @x DECIMAL(18,2) OUTPUT, @a INT', @n = @n OUTPUT, @x = @x OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'3. Presupuesto 2026', N'Presupuesto inicial 2026 cargado',
        CASE WHEN @n > 0 THEN N'OK' ELSE N'FALTA' END, CONCAT(@n, N' claves, aprobado $', FORMAT(@x, N'N2', N'es-MX')),
        CASE WHEN @n > 0 THEN N'' ELSE N'Cargar el Excel en Menú > Presupuesto Inicial' END);

    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio IS NULL OR Ejercicio <> @a';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a INT', @n = @n OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'3. Presupuesto 2026', N'Sin claves de otros años',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'FALTA' END, CONCAT(@n, N' claves que no son de 2026'),
        CASE WHEN @n = 0 THEN N'' ELSE N'Ejecutar 07_Dejar_Solo_Ejercicio_2026.sql' END);

    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.presupuestocalendarizado p WHERE p.Ejercicio = @a
                 AND NOT EXISTS (SELECT 1 FROM dbo.presupuesto_segmentos s WHERE s.PresupuestoCalendarizadoId = p.Id)';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a INT', @n = @n OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'3. Presupuesto 2026', N'Todas las claves tienen sus segmentos guardados',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' claves sin segmentos'),
        CASE WHEN @n = 0 THEN N'' ELSE N'Presupuesto > Reprocesar catálogos (los completa)' END);

    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @a
                 AND ABS(ISNULL(PorLiberar,0) + ISNULL(Enero,0)+ISNULL(Febrero,0)+ISNULL(Marzo,0)+ISNULL(Abril,0)+ISNULL(Mayo,0)+ISNULL(Junio,0)
                         +ISNULL(Julio,0)+ISNULL(Agosto,0)+ISNULL(Septiembre,0)+ISNULL(Octubre,0)+ISNULL(Noviembre,0)+ISNULL(Diciembre,0)
                         - ISNULL(Aprobado,0)) > 0.005';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a INT', @n = @n OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'3. Presupuesto 2026', N'Meses + por liberar = aprobado en cada clave',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' claves no cuadran'), N'');
END

SELECT @n = (SELECT COUNT(*) FROM dbo.adecuaciones) + (SELECT COUNT(*) FROM dbo.adecuacionmovimientos);
INSERT #chk VALUES (N'3. Presupuesto 2026', N'Adecuaciones de años anteriores borradas',
    CASE WHEN @n = 0 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' registros en adecuaciones/movimientos'),
    CASE WHEN @n = 0 THEN N'' ELSE N'Si son de 2025, ejecutar 07. Si son pruebas de 2026, se pueden quedar.' END);
SELECT @n = COUNT(*) FROM dbo.ministraciones WHERE Anio <> @Anio;
INSERT #chk VALUES (N'3. Presupuesto 2026', N'Ministraciones de años anteriores borradas',
    CASE WHEN @n = 0 THEN N'OK' ELSE N'FALTA' END, CONCAT(@n, N' ministraciones de otros años'),
    CASE WHEN @n = 0 THEN N'' ELSE N'Ejecutar 07_Dejar_Solo_Ejercicio_2026.sql' END);
SELECT @n = COUNT(*) FROM dbo.cat_aniogasto WHERE Clave IN (N'25', N'26');
INSERT #chk VALUES (N'3. Presupuesto 2026', N'Años de gasto 25 y 26 en cat_aniogasto',
    CASE WHEN @n = 2 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' de 2'),
    CASE WHEN @n = 2 THEN N'' ELSE N'El 26 lo agrega el script 03; hay claves 2026 con año de gasto 25' END);

-------------------------------------------------------------------------- 4. Programa fondo 2026 (script 08)
IF COL_LENGTH(N'dbo.cat_programafondo', N'ClaveCompuesta') IS NULL OR COL_LENGTH(N'dbo.cat_programafondo', N'Anio') IS NULL
    INSERT #chk VALUES (N'4. Programa fondo', N'Columnas Anio y ClaveCompuesta', N'FALTA', N'', N'Ejecutar 08_Catalogo_ProgramaFondo_2026.sql');
ELSE
BEGIN
    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.cat_programafondo WHERE Anio = @a';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a INT', @n = @n OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'4. Programa fondo', N'Catálogo 2026 cargado (239 programas)',
        CASE WHEN @n = 239 THEN N'OK' WHEN @n > 0 THEN N'AVISO' ELSE N'FALTA' END, CONCAT(@n, N' programas 2026'),
        CASE WHEN @n = 239 THEN N'' ELSE N'Ejecutar 08' END);
    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.cat_programafondo WHERE Anio IS NULL';
    EXEC sp_executesql @sql, N'@n INT OUTPUT', @n = @n OUTPUT;
    INSERT #chk VALUES (N'4. Programa fondo', N'Programas 2025 borrados',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' programas sin año'),
        CASE WHEN @n = 0 THEN N'' ELSE N'Ejecutar la versión nueva del 08 (borra los de 2025)' END);
    INSERT #chk VALUES (N'4. Programa fondo', N'Llave única Anio + ClaveCompuesta',
        CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_cat_programafondo_Anio_ClaveCompuesta') THEN N'OK' ELSE N'FALTA' END, N'',
        CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_cat_programafondo_Anio_ClaveCompuesta') THEN N'' ELSE N'Ejecutar 08' END);
END
SELECT @n = COUNT(*) FROM dbo.cat_ramo WHERE Clave = N'56';
INSERT #chk VALUES (N'4. Programa fondo', N'Ramo 56 dado de alta', CASE WHEN @n > 0 THEN N'OK' ELSE N'FALTA' END, N'', CASE WHEN @n > 0 THEN N'' ELSE N'Ejecutar 08' END);

IF COL_LENGTH(N'dbo.cat_estructuraclave', N'SegmentosLlave') IS NULL
    INSERT #chk VALUES (N'4. Programa fondo', N'Búsqueda del PF por TR+FF+RA (estructura 2026)', N'FALTA', N'Faltan columnas SegmentosLlave/ColumnaAnio', N'Ejecutar 08');
ELSE
BEGIN
    SET @sql = N'SELECT @s = CONCAT(ColumnaClave, N'' / '', SegmentosLlave, N'' / '', ColumnaAnio) FROM dbo.cat_estructuraclave WHERE Anio = @a AND Abreviatura = N''PF''';
    EXEC sp_executesql @sql, N'@s NVARCHAR(400) OUTPUT, @a INT', @s = @s OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'4. Programa fondo', N'Búsqueda del PF por TR+FF+RA (estructura 2026)',
        CASE WHEN @s = N'ClaveCompuesta / TR,FF,RA / Anio' THEN N'OK' ELSE N'FALTA' END, @s,
        CASE WHEN @s = N'ClaveCompuesta / TR,FF,RA / Anio' THEN N'' ELSE N'Ejecutar 08' END);
    INSERT #chk VALUES (N'4. Programa fondo', N'Vista vw_estructuraclave con las columnas nuevas',
        CASE WHEN COL_LENGTH(N'dbo.vw_estructuraclave', N'SegmentosLlave') IS NOT NULL THEN N'OK' ELSE N'FALTA' END, N'',
        CASE WHEN COL_LENGTH(N'dbo.vw_estructuraclave', N'SegmentosLlave') IS NOT NULL THEN N'' ELSE N'Ejecutar 08' END);
END

-------------------------------------------------------------------------- 5. Reproceso de catálogos (botón en Presupuesto)
IF COL_LENGTH(N'dbo.presupuestocalendarizado', N'Ejercicio') IS NOT NULL AND OBJECT_ID(N'dbo.presupuesto_segmentos', N'U') IS NOT NULL
BEGIN
    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.presupuestocalendarizado WHERE Ejercicio = @a AND ProgramaFondoId IS NULL';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a INT', @n = @n OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'5. Reproceso', N'Claves 2026 con su ProgramaFondoId',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'FALTA' END, CONCAT(@n, N' claves sin programa fondo'),
        CASE WHEN @n = 0 THEN N'' ELSE N'Instalar el código nuevo y pulsar Presupuesto > Reprocesar catálogos (2026)' END);

    SET @sql = N'SELECT @n = COUNT(*) FROM dbo.presupuesto_segmentos s JOIN dbo.presupuestocalendarizado p ON p.Id = s.PresupuestoCalendarizadoId
                 WHERE p.Ejercicio = @a AND s.Abreviatura = N''OG'' AND s.CatalogoId IS NULL';
    EXEC sp_executesql @sql, N'@n INT OUTPUT, @a INT', @n = @n OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'5. Reproceso', N'Partidas (OG) encontradas en su catálogo',
        CASE WHEN @n = 0 THEN N'OK' ELSE N'AVISO' END, CONCAT(@n, N' segmentos OG sin catálogo'),
        CASE WHEN @n = 0 THEN N'' ELSE N'Con el ClavePresupuestalService nuevo, pulsar Reprocesar catálogos' END);

    -- Lo que todavía queda sin catálogo, por segmento
    SET @sql = N'SELECT @s = STUFF((
                     SELECT N'', '' + t.Abreviatura + N'': '' + CAST(t.n AS NVARCHAR(10))
                     FROM (SELECT s.Abreviatura, COUNT(DISTINCT s.Valor) AS n
                           FROM dbo.presupuesto_segmentos s JOIN dbo.presupuestocalendarizado p ON p.Id = s.PresupuestoCalendarizadoId
                           WHERE p.Ejercicio = @a AND s.TablaCatalogo IS NOT NULL AND s.CatalogoId IS NULL
                           GROUP BY s.Abreviatura) t
                     ORDER BY t.Abreviatura
                     FOR XML PATH(''''), TYPE).value(''.'', ''NVARCHAR(400)''), 1, 2, N'''')';
    EXEC sp_executesql @sql, N'@s NVARCHAR(400) OUTPUT, @a INT', @s = @s OUTPUT, @a = @Anio;
    INSERT #chk VALUES (N'5. Reproceso', N'Valores que siguen sin catálogo (valores distintos por segmento)',
        CASE WHEN @s IS NULL THEN N'OK' ELSE N'AVISO' END, ISNULL(@s, N'ninguno'),
        CASE WHEN @s IS NULL THEN N'' ELSE N'Ver el detalle en Presupuesto > botón "valores sin catálogo" (p. ej. municipios 910/913/915)' END);
END

-------------------------------------------------------------------------- 6. BDSICOFIN (nombre de la obra)
IF DB_ID(N'BDSICOFIN') IS NULL
    INSERT #chk VALUES (N'6. BDSICOFIN', N'Base BDSICOFIN en este servidor', N'AVISO', N'No está en este servidor',
        N'Si está en otro servidor, ajustar BDSICOFINConnectionString en Web.config');
ELSE
BEGIN
    BEGIN TRY
        SET @sql = N'SELECT @n = COUNT(*) FROM BDSICOFIN.dbo.tblp_SP_financiero WHERE anio = N''2026''';
        EXEC sp_executesql @sql, N'@n INT OUTPUT', @n = @n OUTPUT;
        SET @sql = N'SELECT @m = COUNT(*) FROM BDSICOFIN.dbo.tblp_SP_general';
        EXEC sp_executesql @sql, N'@m INT OUTPUT', @m = @m OUTPUT;
        INSERT #chk VALUES (N'6. BDSICOFIN', N'Tablas tblp_SP_financiero y tblp_SP_general',
            N'OK', CONCAT(@n, N' registros financieros 2026, ', @m, N' obras/acciones'),
            N'El usuario de Web.config también debe poder leerlas (permiso SELECT)');
    END TRY
    BEGIN CATCH
        INSERT #chk VALUES (N'6. BDSICOFIN', N'Tablas tblp_SP_financiero y tblp_SP_general', N'FALTA', LEFT(ERROR_MESSAGE(), 400),
            N'Dar permiso de lectura o revisar los nombres de las tablas');
    END CATCH
END

-------------------------------------------------------------------------- Resultado
SELECT Seccion, Revision, Resultado, Detalle, QueHacer AS [Qué hacer]
FROM #chk ORDER BY Orden;

SELECT SUM(CASE WHEN Resultado = N'OK' THEN 1 ELSE 0 END) AS OK,
       SUM(CASE WHEN Resultado = N'AVISO' THEN 1 ELSE 0 END) AS Avisos,
       SUM(CASE WHEN Resultado = N'FALTA' THEN 1 ELSE 0 END) AS Faltan
FROM #chk;
