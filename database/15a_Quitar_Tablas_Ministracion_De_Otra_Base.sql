/* =====================================================================================
   SIAP · 15a · Quitar las tablas de ministración creadas por error en OTRA base
   -------------------------------------------------------------------------------------
   Úselo solo si ejecutó el script 15 con otra base seleccionada (por ejemplo master)
   y ahí quedaron ministracion, ministracion_enlace y ministracion_cancelacion.

   1. En SSMS seleccione la base donde se ejecutó por error (la que se veía arriba).
   2. Ejecute este script. Solo borra esas tablas si:
        - en esa base NO existe presupuestocalendarizado (o sea, no es la base de SIAP), y
        - las tablas están vacías.
   En la base de SIAP no hace nada.
   ===================================================================================== */
SET NOCOUNT ON;
DECLARE @db NVARCHAR(128) = DB_NAME();

IF OBJECT_ID(N'dbo.presupuestocalendarizado', N'U') IS NOT NULL
BEGIN
    RAISERROR(N'La base %s ES la de SIAP: aquí no se borra nada. Seleccione la base donde se ejecutó el 15 por error.', 16, 1, @db);
    RETURN;
END

IF (OBJECT_ID(N'dbo.ministracion_cancelacion', N'U') IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ministracion_cancelacion))
   OR (OBJECT_ID(N'dbo.ministracion_enlace', N'U') IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ministracion_enlace))
   OR (OBJECT_ID(N'dbo.ministracion', N'U') IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ministracion))
BEGIN
    RAISERROR(N'Las tablas de ministración de la base %s tienen registros: no se borran. Avise antes de seguir.', 16, 1, @db);
    RETURN;
END

IF OBJECT_ID(N'dbo.vw_ministrado_clave_mes', N'V') IS NOT NULL DROP VIEW dbo.vw_ministrado_clave_mes;
IF OBJECT_ID(N'dbo.ministracion_clave', N'U') IS NOT NULL DROP TABLE dbo.ministracion_clave;
IF OBJECT_ID(N'dbo.ministracion_cancelacion', N'U') IS NOT NULL DROP TABLE dbo.ministracion_cancelacion;
IF OBJECT_ID(N'dbo.ministracion_enlace', N'U') IS NOT NULL DROP TABLE dbo.ministracion_enlace;
IF OBJECT_ID(N'dbo.ministracion', N'U') IS NOT NULL DROP TABLE dbo.ministracion;
PRINT CONCAT(N'Listo: se quitaron las tablas de ministración de la base ', @db, N'. Ahora ejecute el 15 (ya trae USE [SIAP_DB]).');
