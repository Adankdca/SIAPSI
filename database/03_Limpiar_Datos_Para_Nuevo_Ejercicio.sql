/* =====================================================================
   SIAP - Limpieza de datos para cargar un nuevo ejercicio (SQL Server)

   Deja la base solo con:
     - Los 34 catálogos (cat_*)
     - usuarios y usuarios_accesos
     - tblc_SIAP_Configuracion y tblc_SIAP_Firmantes (si existen)
     - bitacora_logs (opcional, ver @BorrarBitacora)

   Borra todo lo generado por la operación:
     presupuestocalendarizado, adecuaciones, adecuacionmovimientos,
     apartados_presupuesto, ministraciones, cancelaciones_ministraciones,
     gastos, ingresos_presupuesto, tblp_pre_historialcargamasiva,
     presupuesto_segmentos (si ya se ejecutó el script 04)

   Además agrega el año 2026 a cat_aniogasto si no existe.

   CÓMO USARLO
     1. Respaldar la base (línea BACKUP de abajo).
     2. Ejecutar con @Confirmar = 0: solo muestra lo que se borraría.
     3. Cambiar @Confirmar = 1 y ejecutar de nuevo para borrar.
   Todo corre en una transacción: si algo falla, no se borra nada.
   ===================================================================== */
USE [SIAP_DB];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Respaldo recomendado antes de borrar (ajustar la ruta):
-- BACKUP DATABASE [SIAP_DB] TO DISK = N'C:\Respaldos\SIAP_DB_antes_limpieza.bak' WITH INIT, COMPRESSION;

DECLARE @Confirmar      BIT = 0;   -- 0 = solo mostrar, 1 = borrar
DECLARE @BorrarBitacora BIT = 0;   -- 1 = también vaciar bitacora_logs

/* ---------- 1. Lo que hay hoy ---------- */
SELECT Tabla, Registros,
       CASE WHEN Accion = 'B' THEN N'SE BORRA'
            WHEN Accion = 'O' AND @BorrarBitacora = 1 THEN N'SE BORRA (opcional)'
            ELSE N'SE CONSERVA' END AS Accion
FROM (
    SELECT t.name AS Tabla,
           SUM(p.rows) AS Registros,
           CASE
               WHEN t.name IN (N'presupuestocalendarizado', N'adecuaciones', N'adecuacionmovimientos',
                               N'apartados_presupuesto', N'ministraciones', N'cancelaciones_ministraciones',
                               N'gastos', N'ingresos_presupuesto', N'tblp_pre_historialcargamasiva', N'presupuesto_segmentos') THEN 'B'
               WHEN t.name = N'bitacora_logs' THEN 'O'
               ELSE 'C'
           END AS Accion
    FROM sys.tables t
    INNER JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
    GROUP BY t.name
) x
ORDER BY CASE Accion WHEN 'B' THEN 0 WHEN 'O' THEN 1 ELSE 2 END, Tabla;

IF @Confirmar = 0
BEGIN
    PRINT N'Modo de prueba: no se borró nada. Cambie @Confirmar = 1 para ejecutar la limpieza.';
    RETURN;
END

/* ---------- 2. Borrado (hijos antes que padres, por las llaves foráneas) ---------- */
BEGIN TRY
    BEGIN TRANSACTION;

    DELETE FROM dbo.[cancelaciones_ministraciones];
    DELETE FROM dbo.[ministraciones];
    DELETE FROM dbo.[gastos];
    DELETE FROM dbo.[adecuacionmovimientos];
    DELETE FROM dbo.[adecuaciones];
    DELETE FROM dbo.[apartados_presupuesto];
    DELETE FROM dbo.[ingresos_presupuesto];
    IF OBJECT_ID(N'dbo.presupuesto_segmentos', N'U') IS NOT NULL
        DELETE FROM dbo.[presupuesto_segmentos];
    DELETE FROM dbo.[presupuestocalendarizado];
    DELETE FROM dbo.[tblp_pre_historialcargamasiva];

    IF @BorrarBitacora = 1
        DELETE FROM dbo.[bitacora_logs];

    /* Reiniciar los Id para que el nuevo ejercicio empiece en 1.
       Solo se reinicia la tabla que ya tuvo registros: en una tabla que nunca
       tuvo filas, RESEED 0 haría que el primer Id fuera 0. */
    DECLARE @tabla SYSNAME, @sql NVARCHAR(400);
    DECLARE c CURSOR LOCAL FAST_FORWARD FOR
        SELECT t.name
        FROM sys.identity_columns ic
        INNER JOIN sys.tables t ON t.object_id = ic.object_id
        WHERE ic.last_value IS NOT NULL
          AND (t.name IN (N'presupuestocalendarizado', N'adecuaciones', N'adecuacionmovimientos',
                          N'apartados_presupuesto', N'ministraciones', N'cancelaciones_ministraciones',
                          N'gastos', N'ingresos_presupuesto', N'tblp_pre_historialcargamasiva', N'presupuesto_segmentos')
               OR (t.name = N'bitacora_logs' AND @BorrarBitacora = 1));
    OPEN c;
    FETCH NEXT FROM c INTO @tabla;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'DBCC CHECKIDENT (''dbo.' + QUOTENAME(@tabla) + N''', RESEED, 0) WITH NO_INFOMSGS;';
        EXEC sys.sp_executesql @sql;
        FETCH NEXT FROM c INTO @tabla;
    END
    CLOSE c;
    DEALLOCATE c;

    /* ---------- 3. Año 2026 en el catálogo (segmento AG de la clave = '26') ---------- */
    IF NOT EXISTS (SELECT 1 FROM dbo.[cat_aniogasto] WHERE Clave = N'26')
        INSERT INTO dbo.[cat_aniogasto] (Clave, Descripcion) VALUES (N'26', N'2026');

    COMMIT TRANSACTION;
    PRINT N'Limpieza terminada.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @msg NVARCHAR(2048) = ERROR_MESSAGE();
    RAISERROR(N'La limpieza se canceló y no se borró nada: %s', 16, 1, @msg);
    RETURN;
END CATCH

/* ---------- 4. Resultado ---------- */
SELECT t.name AS Tabla, SUM(p.rows) AS Registros
FROM sys.tables t
INNER JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
GROUP BY t.name
ORDER BY t.name;
GO
