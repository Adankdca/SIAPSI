/* =====================================================================================
   SIAP · 14 · Llave única del catálogo Programa Fondo (Anio + ClaveCompuesta)
   -------------------------------------------------------------------------------------
   Corrige el FALTA del script 09: "4. Programa fondo · Llave única Anio + ClaveCompuesta".
   - Si hay programas repetidos (mismo año y misma clave compuesta), los MUESTRA y NO crea
     el índice. Mándame la lista para decidir cuál se queda.
   - Si no hay repetidos, crea el índice.
   No borra ni cambia datos.
   ===================================================================================== */
SET NOCOUNT ON;
-- Los índices filtrados requieren estas opciones
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_cat_programafondo_Anio_ClaveCompuesta'
                                         AND object_id = OBJECT_ID(N'dbo.cat_programafondo'))
BEGIN
    PRINT N'La llave única ya existe. No hay nada que hacer.';
    RETURN;
END

-- Programas repetidos por año y clave compuesta
SELECT c.Anio, c.ClaveCompuesta, c.Id, c.Clave, c.Descripcion,
       COUNT(*) OVER (PARTITION BY c.Anio, c.ClaveCompuesta) AS VecesRepetido
INTO #rep
FROM dbo.cat_programafondo c
WHERE c.Anio IS NOT NULL AND c.ClaveCompuesta IS NOT NULL;

IF EXISTS (SELECT 1 FROM #rep WHERE VecesRepetido > 1)
BEGIN
    SELECT Anio, ClaveCompuesta, Id, Clave, Descripcion, VecesRepetido
    FROM #rep WHERE VecesRepetido > 1
    ORDER BY Anio, ClaveCompuesta, Id;
    PRINT N'HAY PROGRAMAS REPETIDOS (ver la lista). No se creó la llave única.';
    RETURN;
END

CREATE UNIQUE INDEX UX_cat_programafondo_Anio_ClaveCompuesta
    ON dbo.cat_programafondo (Anio, ClaveCompuesta) WHERE Anio IS NOT NULL AND ClaveCompuesta IS NOT NULL;
PRINT N'Llave única creada. Vuelva a ejecutar el script 09.';
