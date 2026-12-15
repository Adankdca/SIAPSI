/* =====================================================================================
   SIAP · 13 · Limpiar TODO lo capturado para iniciar de nuevo la alimentación
   -------------------------------------------------------------------------------------
   Deja la base como recién instalada, lista para cargar desde cero:
     1) el presupuesto inicial (Excel),
     2) las adecuaciones (PDF de SIAHE o captura),
     3) después, ministraciones.

   SE BORRA (todos los ejercicios):
     presupuesto_afectaciones        afectaciones de las adecuaciones (apartados, por recibir)
     adecuacion_calendario           calendario de cada movimiento
     adecuacionmovimientos           movimientos (renglones) de las adecuaciones
     adecuaciones                    adecuaciones
     oficios_adecuacion              oficios de autorización
     cancelaciones_ministraciones    cancelaciones de ministraciones
     ministraciones                  ministraciones
     gastos                          gastos
     apartados_presupuesto           apartados
     ingresos_presupuesto            ingresos
     presupuesto_segmentos           segmentos de cada clave
     presupuestocalendarizado        claves presupuestales (presupuesto inicial y claves nuevas)
     tblp_pre_historialcargamasiva   historial de cargas del presupuesto inicial
     ministracion, ministracion_enlace, ministracion_clave, ministracion_cancelacion
                                     ministraciones del módulo nuevo (script 15), si existen
     bitacora_logs                   SOLO si @BorrarBitacora = 1

   SE CONSERVA:
     todos los catálogos (cat_*), incluidos los de adecuaciones (tipos, reglas, estatus,
     operaciones), cat_estructuraclave (estructura de la clave 2026) y el catálogo de
     Programa Fondo; usuarios y usuarios_accesos (permisos); tblc_SIAP_Configuracion y
     tblc_SIAP_Firmantes; tablas de correspondencia (están en otra base); la estructura
     (tablas, columnas, índices).

   SEGURIDAD
     - Con @Confirmar = 0 (como viene) SOLO MUESTRA lo que hay y lo que se borraría.
     - Con @Confirmar = 1 borra. Todo va en una transacción: si algo falla, no se borra nada.
     - Antes de borrar revisa que ninguna OTRA tabla (no incluida en la lista) tenga
       registros que apunten a estas tablas; si encuentra alguna, se detiene sin borrar.
     - Los Id se reinician para que todo empiece en 1.

   ANTES: respaldar la base (línea BACKUP de abajo).
   DESPUÉS: borrar a mano los archivos subidos (ver el LEEME) y ejecutar los scripts 09 y 11.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Respaldo recomendado antes de borrar (ajustar la ruta y el nombre de la base):
-- BACKUP DATABASE [SIAP_DB] TO DISK = N'C:\Respaldos\SIAP_DB_antes_de_limpiar.bak' WITH INIT, COMPRESSION;

DECLARE @Confirmar      BIT = 0;   -- 0 = solo revisar, 1 = BORRAR
DECLARE @BorrarBitacora BIT = 0;   -- 1 = también vaciar la bitácora (bitacora_logs)

-------------------------------------------------------------------------- Tablas a limpiar
-- En orden de borrado: primero las que dependen de otras.
DECLARE @t TABLE (Orden INT PRIMARY KEY, Tabla SYSNAME, Descripcion NVARCHAR(100));
INSERT INTO @t VALUES
 ( 1, N'presupuesto_afectaciones',      N'Afectaciones de adecuaciones'),
 ( 2, N'cancelaciones_ministraciones',  N'Cancelaciones de ministraciones'),
 ( 3, N'ministraciones',                N'Ministraciones'),
 ( 4, N'gastos',                        N'Gastos'),
 ( 5, N'adecuacion_calendario',         N'Calendario de movimientos de adecuación'),
 ( 6, N'adecuacionmovimientos',         N'Movimientos de adecuación'),
 ( 7, N'adecuaciones',                  N'Adecuaciones'),
 ( 8, N'oficios_adecuacion',            N'Oficios de autorización'),
 ( 9, N'apartados_presupuesto',         N'Apartados'),
 (10, N'ingresos_presupuesto',          N'Ingresos'),
 (11, N'presupuesto_segmentos',         N'Segmentos de las claves'),
 (12, N'presupuestocalendarizado',      N'Claves presupuestales'),
 (13, N'tblp_pre_historialcargamasiva', N'Historial de cargas del presupuesto inicial'),
 (15, N'ministracion_cancelacion',      N'Cancelaciones de ministraciones (módulo nuevo)'),
 (16, N'ministracion_clave',            N'Detalle por clave de las ministraciones'),
 (17, N'ministracion_enlace',           N'Renglones del volante'),
 (18, N'ministracion',                  N'Ministraciones (módulo nuevo, script 15)');
IF @BorrarBitacora = 1 INSERT INTO @t VALUES (14, N'bitacora_logs', N'Bitácora');

-- Solo las que existen en esta base
DELETE FROM @t WHERE OBJECT_ID(N'dbo.' + QUOTENAME(Tabla), N'U') IS NULL;

-------------------------------------------------------------------------- 1. Qué hay hoy
DECLARE @Antes TABLE (Tabla SYSNAME PRIMARY KEY, Registros BIGINT);
INSERT INTO @Antes
SELECT t.name, SUM(p.rows)
FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE t.schema_id = SCHEMA_ID(N'dbo')
GROUP BY t.name;

SELECT x.Orden, x.Tabla, x.Descripcion, a.Registros,
       CASE WHEN @Confirmar = 1 THEN N'SE BORRA' ELSE N'se borraría' END AS Accion
FROM @t x JOIN @Antes a ON a.Tabla = x.Tabla
ORDER BY x.Orden;

-- Resumen por ejercicio de lo que se va a perder
IF OBJECT_ID(N'dbo.presupuestocalendarizado', N'U') IS NOT NULL
    SELECT Ejercicio, COUNT(*) AS Claves, SUM(ISNULL(Aprobado, 0)) AS Aprobado, SUM(ISNULL(Modificado, 0)) AS Modificado
    FROM dbo.presupuestocalendarizado GROUP BY Ejercicio ORDER BY Ejercicio;
IF OBJECT_ID(N'dbo.adecuaciones', N'U') IS NOT NULL
    SELECT Ejercicio, COUNT(*) AS Adecuaciones, SUM(ISNULL(MontoTotal, 0)) AS Total
    FROM dbo.adecuaciones GROUP BY Ejercicio ORDER BY Ejercicio;

-- Lo que se conserva (para confirmar que catálogos y usuarios siguen ahí)
SELECT a.Tabla, a.Registros, N'se conserva' AS Accion
FROM @Antes a
WHERE NOT EXISTS (SELECT 1 FROM @t x WHERE x.Tabla = a.Tabla)
ORDER BY CASE WHEN a.Tabla LIKE N'cat[_]%' THEN 1 ELSE 0 END, a.Tabla;

-------------------------------------------------------------------------- 2. ¿Otra tabla apunta a éstas?
-- Llaves foráneas desde tablas que NO están en la lista y que tienen registros
DECLARE @Ajenas TABLE (TablaHija SYSNAME, Columna SYSNAME, Apunta SYSNAME, Registros BIGINT);
INSERT INTO @Ajenas (TablaHija, Columna, Apunta, Registros)
SELECT OBJECT_NAME(fk.parent_object_id), c.name, OBJECT_NAME(fk.referenced_object_id), a.Registros
FROM sys.foreign_keys fk
JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = fk.object_id
JOIN sys.columns c ON c.object_id = fc.parent_object_id AND c.column_id = fc.parent_column_id
JOIN @Antes a ON a.Tabla = OBJECT_NAME(fk.parent_object_id)
WHERE OBJECT_NAME(fk.referenced_object_id) IN (SELECT Tabla FROM @t)
  AND OBJECT_NAME(fk.parent_object_id) NOT IN (SELECT Tabla FROM @t)
  AND a.Registros > 0;

IF EXISTS (SELECT 1 FROM @Ajenas)
BEGIN
    SELECT TablaHija AS [Tabla que apunta], Columna, Apunta AS [Tabla a limpiar], Registros FROM @Ajenas;
    RAISERROR(N'Hay otras tablas con registros que apuntan a las que se van a limpiar (ver la lista). No se borró nada. Avise para incluirlas.', 16, 1);
    RETURN;
END

IF @Confirmar = 0
BEGIN
    PRINT N'MODO REVISIÓN: no se borró nada. Revise las listas y, si todo está bien, ponga @Confirmar = 1 y ejecute de nuevo.';
    RETURN;
END

-------------------------------------------------------------------------- 3. Borrado
BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @tabla SYSNAME, @sql NVARCHAR(500), @n INT;
    DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT Tabla FROM @t ORDER BY Orden;
    OPEN c; FETCH NEXT FROM c INTO @tabla;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'DELETE FROM dbo.' + QUOTENAME(@tabla) + N';';
        EXEC sys.sp_executesql @sql;
        SET @n = @@ROWCOUNT;
        PRINT N'  ' + @tabla + N': ' + CAST(@n AS NVARCHAR(20)) + N' registros borrados';
        FETCH NEXT FROM c INTO @tabla;
    END
    CLOSE c; DEALLOCATE c;

    -- Reiniciar los Id para que todo empiece en 1.
    -- Solo en tablas que ya tuvieron registros (en una tabla que nunca los tuvo, RESEED 0 daría Id 0).
    DECLARE r CURSOR LOCAL FAST_FORWARD FOR
        SELECT t.name FROM sys.identity_columns ic JOIN sys.tables t ON t.object_id = ic.object_id
        WHERE ic.last_value IS NOT NULL AND t.name IN (SELECT Tabla FROM @t);
    OPEN r; FETCH NEXT FROM r INTO @tabla;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'DBCC CHECKIDENT (''dbo.' + QUOTENAME(@tabla) + N''', RESEED, 0) WITH NO_INFOMSGS;';
        EXEC sys.sp_executesql @sql;
        FETCH NEXT FROM r INTO @tabla;
    END
    CLOSE r; DEALLOCATE r;

    COMMIT TRANSACTION;
    PRINT N'LIMPIEZA TERMINADA. Siguiente paso: borrar los archivos subidos (LEEME) y ejecutar los scripts 09 y 11.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @msg NVARCHAR(2000) = N'No se borró nada. Error: ' + ERROR_MESSAGE();
    RAISERROR(@msg, 16, 1);
    RETURN;
END CATCH;

-------------------------------------------------------------------------- 4. Verificación
SELECT x.Orden, x.Tabla, SUM(p.rows) AS RegistrosAhora,
       CASE WHEN SUM(p.rows) = 0 THEN N'OK vacía' ELSE N'REVISAR' END AS Resultado
FROM @t x
JOIN sys.tables t ON t.name = x.Tabla AND t.schema_id = SCHEMA_ID(N'dbo')
JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
GROUP BY x.Orden, x.Tabla
ORDER BY x.Orden;

SELECT
    (SELECT COUNT(*) FROM dbo.usuarios) AS Usuarios,
    (SELECT COUNT(*) FROM dbo.cat_estructuraclave) AS SegmentosEstructuraClave,
    (SELECT COUNT(*) FROM dbo.cat_adecuacion_tipo) AS TiposAdecuacion,
    (SELECT COUNT(*) FROM dbo.cat_adecuacion_regla) AS ReglasAdecuacion;
