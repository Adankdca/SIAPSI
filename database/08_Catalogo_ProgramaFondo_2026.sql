/* =====================================================================================
   SIAP · 08 · Catálogo de Programa Fondo 2026 (Secretaría de Finanzas, Sistema Presupuestario 2026)
   -------------------------------------------------------------------------------------
   Qué hace (se puede ejecutar más de una vez):
     1. cat_programafondo: agrega Anio, ClaveCompuesta y Activo.
          ClaveCompuesta = Tipo de recurso + Fuente + Ramo + Clave   (ej. 1528C001-00)
          Es la llave única del programa: la Clave sola se repite (X001-00 existe en varios
          ramos) y Ramo + Clave también (A4 X001-00 existe con tipo de recurso 1 y 2).
     2. cat_ramo: da de alta los ramos del catálogo que falten (p. ej. 56).
     3. Carga los 239 programas 2026 con su tipo de recurso, fuente y ramo (los Id se buscan
        por clave en cat_tiporecurso, cat_fuentefinanciamiento y cat_ramo). Si ya existen,
        actualiza la descripción.
     4. Borra los programas anteriores (formato 2025, sin año): primero quita la referencia
        ProgramaFondoId de las claves que apunten a ellos (se vuelve a llenar con "Reprocesar
        catálogos"). Si alguna ministración todavía apunta a uno, ese no se borra y se reporta.
     5. cat_estructuraclave 2026: el segmento PF se busca por TR+FF+RA+PF en el catálogo del
        año (columnas nuevas SegmentosLlave y ColumnaAnio), ya no solo dentro del ramo.
   Después de ejecutarlo: en SIAP, Presupuesto > "Reprocesar catálogos" (ejercicio 2026)
   para llenar ProgramaFondoId de todas las claves. No se recarga el presupuesto.
   ===================================================================================== */
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Anio INT = 2026;

-------------------------------------------------------------------------- 1. Columnas nuevas
IF COL_LENGTH(N'dbo.cat_programafondo', N'Anio') IS NULL
    ALTER TABLE dbo.cat_programafondo ADD Anio INT NULL;
IF COL_LENGTH(N'dbo.cat_programafondo', N'ClaveCompuesta') IS NULL
    ALTER TABLE dbo.cat_programafondo ADD ClaveCompuesta NVARCHAR(20) NULL;
IF COL_LENGTH(N'dbo.cat_programafondo', N'Activo') IS NULL
    ALTER TABLE dbo.cat_programafondo ADD Activo BIT NOT NULL CONSTRAINT DF_cat_programafondo_Activo DEFAULT (1);
IF COL_LENGTH(N'dbo.cat_estructuraclave', N'SegmentosLlave') IS NULL
    ALTER TABLE dbo.cat_estructuraclave ADD SegmentosLlave NVARCHAR(100) NULL;
IF COL_LENGTH(N'dbo.cat_estructuraclave', N'ColumnaAnio') IS NULL
    ALTER TABLE dbo.cat_estructuraclave ADD ColumnaAnio NVARCHAR(128) NULL;
GO

DECLARE @Anio INT = 2026;

BEGIN TRANSACTION;

-------------------------------------------------------------------------- 2. Ramos que falten
DECLARE @ramos TABLE (Clave NVARCHAR(10) PRIMARY KEY, Descripcion NVARCHAR(255));
INSERT INTO @ramos (Clave, Descripcion) VALUES
    (N'04', N'Gobernación'),
    (N'08', N'Agricultura y Desarrollo Rural'),
    (N'09', N'Infraestructura, Comunicaciones y Transportes'),
    (N'11', N'Educación Pública'),
    (N'12', N'Salud'),
    (N'14', N'Trabajo y Previsión Social'),
    (N'15', N'Desarrollo Agrario, Territorial y Urbano'),
    (N'16', N'Medio Ambiente y Recursos Naturales'),
    (N'20', N'Bienestar'),
    (N'23', N'Provisiones Salariales y Económicas'),
    (N'28', N'Participaciones a Entidades Federativas y Municipios'),
    (N'33', N'Aportaciones Federales para Entidades Federativas y Municipios'),
    (N'36', N'Seguridad y Protección Ciudadana'),
    (N'47', N'Entidades no Sectorizadas'),
    (N'48', N'Cultura'),
    (N'54', N'Mujeres'),
    (N'56', N'Servicios de Salud del Instituto Mexicano del Seguro Social para el Bienestar'),
    (N'A1', N'Ingresos Estatales'),
    (N'A2', N'Financiamientos y Empréstitos'),
    (N'A3', N'Ingresos por Ventas de Bienes, Prestaciones de Servicios y Otros Ingresos'),
    (N'A4', N'Recursos Estatales'),
    (N'A5', N'Otros Recursos de Libre Disposición'),
    (N'A6', N'Otros Recursos de Transferencias Federales Etiquetadas'),
    (N'TY', N'Petróleos Mexicanos');

INSERT INTO dbo.cat_ramo (Clave, Descripcion)
SELECT r.Clave, r.Descripcion FROM @ramos r
WHERE NOT EXISTS (SELECT 1 FROM dbo.cat_ramo c WHERE c.Clave = r.Clave);
PRINT CONCAT(N'Ramos agregados: ', @@ROWCOUNT);

-------------------------------------------------------------------------- 3. Programas 2026
DECLARE @pf TABLE (TR NVARCHAR(2), FF NVARCHAR(2), RA NVARCHAR(4), Clave NVARCHAR(10), Descripcion NVARCHAR(255));
INSERT INTO @pf (TR, FF, RA, Clave, Descripcion) VALUES
    (N'1', N'1', N'A1', N'X001-00', N'Ingresos Estatales'),
    (N'1', N'1', N'A1', N'X001-01', N'IE - Agua Potable, Drenaje y Tratamiento. Ramo 16 – U074'),
    (N'1', N'1', N'A1', N'X001-02', N'IE - Agua Potable, Drenaje y Tratamiento (Urbano). Ramo 16 – U074'),
    (N'1', N'1', N'A1', N'X001-03', N'IE - Agua Potable, Drenaje y Tratamiento (Rural). Ramo 16 – U074'),
    (N'1', N'1', N'A1', N'X001-04', N'IE - Agua Potable, Drenaje y Tratamiento (Desinfección).Ramo 16 – U074'),
    (N'1', N'1', N'A1', N'X001-05', N'IE - Programa de Apoyo al Empleo (PAE). Ramo 14 - S043'),
    (N'1', N'1', N'A1', N'X001-06', N'IE - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'1', N'A1', N'X001-07', N'IE - FASP. Ramo 33 - I011'),
    (N'1', N'1', N'A1', N'X001-08', N'IE - Programa de Modernización de los Registros Públicos de la Propiedad y Catastro. Ramo 15 – U003'),
    (N'1', N'1', N'A1', N'X001-09', N'IE - Expansión de la Educación Media Superior y Superior. Ramo 11 - U079'),
    (N'1', N'1', N'A1', N'X001-10', N'IE - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'1', N'A1', N'X001-11', N'IE - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'1', N'A1', N'X001-12', N'IE - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'1', N'A1', N'X002-00', N'Cuotas y Aportaciones de Seguridad Social'),
    (N'1', N'2', N'A2', N'X001-00', N'Financiamientos y Empréstitos'),
    (N'1', N'2', N'A2', N'X002-00', N'Obligaciones'),
    (N'1', N'2', N'A2', N'X003-00', N'Bursatilización'),
    (N'1', N'2', N'A2', N'X004-00', N'Reestructuración'),
    (N'1', N'2', N'A2', N'X005-00', N'Refinanciamiento'),
    (N'1', N'4', N'A3', N'X001-00', N'Ingresos Propios'),
    (N'1', N'5', N'28', N'C001-00', N'Fondo General de Participaciones'),
    (N'1', N'5', N'28', N'C001-01', N'FGP - Agua Potable, Drenaje y Tratamiento. Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C001-02', N'FGP - Agua Potable, Drenaje y Tratamiento (Urbano). Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C001-03', N'FGP - Agua Potable, Drenaje y Tratamiento (Rural). Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C001-04', N'FGP - Agua Potable, Drenaje y Tratamiento (Desinfección).Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C001-05', N'FGP - Programa de Apoyo al Empleo (PAE). Ramo 14 – S043'),
    (N'1', N'5', N'28', N'C001-06', N'FGP - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'5', N'28', N'C001-07', N'FGP - Expansión de la Educación Media Superior y Superior. Ramo 11 – U079'),
    (N'1', N'5', N'28', N'C001-08', N'FGP - Pesca y Acuacultura Sustentable . Ramo 08 - S304'),
    (N'1', N'5', N'28', N'C001-09', N'FGP - Sanidad e Inocuidad Agroalimentaria. Ramo 08 – S263'),
    (N'1', N'5', N'28', N'C001-10', N'FGP - FASP. Ramo 33 – I011'),
    (N'1', N'5', N'28', N'C001-11', N'FGP - Investigación y capacitación en cambio climático, sustentabilidad y crecimiento verde. Ramo 16 - Q010'),
    (N'1', N'5', N'28', N'C001-12', N'FGP - Servicios de Registro e Identificación de Población. Ramo 04 - E004'),
    (N'1', N'5', N'28', N'C001-13', N'FGP - Subsidios para las acciones de búsqueda de Personas Desaparecidas y No Localizadas. Ramo 04 – U008'),
    (N'1', N'5', N'28', N'C001-14', N'FGP - Programa de Modernización de los Registros Públicos de la Propiedad y Catastro. Ramo 15 – U003'),
    (N'1', N'5', N'28', N'C001-15', N'FGP - Servicios de Desarrollo Cultural. Ramo 48 – E062'),
    (N'1', N'5', N'28', N'C001-16', N'FGP - Fondo para el Fortalecimiento de las Instituciones de Seguridad Pública (FOFISP). Ramo 36 - U002'),
    (N'1', N'5', N'28', N'C001-17', N'FGP - Programa de Apoyos a la Cultura. Ramo 48 – S268'),
    (N'1', N'5', N'28', N'C001-18', N'FGP - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 – U013'),
    (N'1', N'5', N'28', N'C001-19', N'FGP - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C002-00', N'Fondo de Fomento Municipal'),
    (N'1', N'5', N'28', N'C004-00', N'Fondo de Compensación del I.S.A.N.'),
    (N'1', N'5', N'28', N'C004-01', N'FCISAN - Programa de Apoyos a la Cultura. Ramo 48 – S268'),
    (N'1', N'5', N'28', N'C004-02', N'FCISAN - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C004-03', N'FCISAN - Estímulos a la Creación Artística, Reconocimientos a las Trayectorias y Apoyo al Desarrollo de Proyectos Culturales. Ramo 48 – S282'),
    (N'1', N'5', N'28', N'C004-04', N'FCISAN - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C004-05', N'FCISAN - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C004-06', N'FCISAN - Agua Potable, Drenaje y Tratamiento (Urbano). Ramo16 - U074'),
    (N'1', N'5', N'28', N'C004-07', N'FCISAN - Agua Potable, Drenaje y Tratamiento (Rural). Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C004-08', N'FCISAN - Agua Potable, Drenaje y Tratamiento (Desinfección).Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C005-00', N'Participación por Impuestos Especiales'),
    (N'1', N'5', N'28', N'C005-01', N'PIE - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C006-00', N'Fondo de Fiscalización y Recaudación'),
    (N'1', N'5', N'28', N'C006-01', N'FFR - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'5', N'28', N'C006-02', N'FFR - FASP. Ramo 33 - I011'),
    (N'1', N'5', N'28', N'C006-03', N'FFR - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C006-04', N'FFR - Subsidio para las acciones de búsqueda de Personas Desaparecidas y No Localizadas. Ramo 04 - U008'),
    (N'1', N'5', N'28', N'C006-05', N'FFR - Estímulos a la Creación Artística, Reconocimientos a las Trayectorias y Apoyo al Desarrollo de Proyectos Culturales. Ramo 48 - S282'),
    (N'1', N'5', N'28', N'C006-06', N'FFR - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C007-00', N'Fondo de Compensación'),
    (N'1', N'5', N'28', N'C007-01', N'FC - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'5', N'28', N'C007-02', N'FC - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'5', N'28', N'C008-00', N'Fondo de Extracción de Hidrocarburos'),
    (N'1', N'5', N'28', N'C008-01', N'FEH - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'5', N'28', N'C008-02', N'FEH - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C008-03', N'FEH - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C008-04', N'FEH - Programa para la Prevención y Detección de las Violencias Feminicidas y la Atención de las Causas. Ramo 54 -U012'),
    (N'1', N'5', N'28', N'C009-00', N'Impuesto a la Venta Final de Gasolina y Diesel'),
    (N'1', N'5', N'28', N'C009-01', N'IVFGD - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'5', N'28', N'C009-02', N'IVFGD - Programa de Apoyos a la Cultura. Ramo 48 – S268'),
    (N'1', N'5', N'28', N'C009-03', N'IVFGD - Estímulos a la Creación Artística, Reconocimientos a las Trayectorias y Apoyo al Desarrollo de Proyectos Culturales. Ramo 48 - S282'),
    (N'1', N'5', N'28', N'C009-04', N'IVFGD - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 – U013'),
    (N'1', N'5', N'28', N'C009-05', N'IVFGD - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C009-06', N'IVFGD -  Agua Potable, Drenaje y Tratamiento (Urbano). Ramo16 - U074'),
    (N'1', N'5', N'28', N'C009-07', N'IVFGD -     Programa y/o Fondo: Agua Potable, Drenaje y Tratamiento (Rural). Ramo16 - U074'),
    (N'1', N'5', N'28', N'C009-08', N'IVFGD -  Agua Potable, Drenaje y Tratamiento (Desinfección). Ramo16 - U074'),
    (N'1', N'5', N'28', N'C010-00', N'ISR Participable Estatal'),
    (N'1', N'5', N'28', N'C010-01', N'ISR PE - FASP. Ramo 33 – I011'),
    (N'1', N'5', N'28', N'C010-02', N'ISR PE - Sanidad e Inocuidad Agroalimentaria. Ramo 08 - S263'),
    (N'1', N'5', N'28', N'C010-03', N'ISR PE - Programa de Apoyo al Empleo (PAE). Ramo 14 – S043'),
    (N'1', N'5', N'28', N'C010-04', N'ISR PE - Subsidios para Organismos Descentralizados Estatales. Ramo 11 – U006'),
    (N'1', N'5', N'28', N'C010-05', N'ISR PE - Agua Potable, Drenaje y Tratamiento. Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C010-06', N'ISR PE - Agua Potable, Drenaje y Tratamiento (Urbano). Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C010-07', N'ISR PE - Agua Potable, Drenaje y Tratamiento (Rural). Ramo 16 – U074'),
    (N'1', N'5', N'28', N'C010-08', N'ISR PE - Agua Potable, Drenaje y Tratamiento (Desinfección).Ramo 16 - U074'),
    (N'1', N'5', N'28', N'C010-09', N'ISR PE - Servicios de Registro e Identificación de Población. Ramo 04 - E004'),
    (N'1', N'5', N'28', N'C010-10', N'ISR PE - Programa para la Prevención y Detección de las Violencias Feminicidas y la Atención de las Causas. Ramo 54 - U012'),
    (N'1', N'5', N'28', N'C010-11', N'ISR PE - Expansión de la Educación Media Superior y Superior. Ramo 11 - U079'),
    (N'1', N'5', N'28', N'C010-12', N'ISR PE - Programa de Modernización de los Registros Públicos de la Propiedad y Catastro. Ramo 15 - U003'),
    (N'1', N'5', N'28', N'C010-13', N'ISR PE - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C010-14', N'ISR PE - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C010-15', N'ISR PE - Estímulos a la Creación Artística, Reconocimientos a las Trayectorias y Apoyo al Desarrollo de Proyectos Culturales. Ramo 48 - S320'),
    (N'1', N'5', N'28', N'C010-16', N'ISR PE - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'5', N'28', N'C011-00', N'ISR Participable Municipal'),
    (N'1', N'5', N'28', N'C012-00', N'Impuestos Sobre Automóviles Nuevos'),
    (N'1', N'5', N'28', N'C012-01', N'ISAN - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C012-02', N'ISAN - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'5', N'28', N'C013-00', N'Derechos de Inspección y Vigilancia'),
    (N'1', N'5', N'28', N'C013-01', N'DIV - Servicios de Registro e Identificación de Población. Ramo 04 - E004'),
    (N'1', N'5', N'28', N'C013-02', N'DIV - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C013-03', N'DIV - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C013-04', N'DIV - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C014-00', N'Fondo de Compensación de Repecos y Régimen Intermedio'),
    (N'1', N'5', N'28', N'C015-00', N'Fiscalización'),
    (N'1', N'5', N'28', N'C015-01', N'Fiscalización - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C015-02', N'Fiscalización - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C015-03', N'Fiscalización - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'5', N'28', N'C015-04', N'Fiscalización - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C016-00', N'Multas Federales'),
    (N'1', N'5', N'28', N'C016-01', N'MF - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C017-00', N'Multas Federales No Fiscales'),
    (N'1', N'5', N'28', N'C017-01', N'MFNF - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C018-00', N'ISR por Enajenación de Bienes'),
    (N'1', N'5', N'28', N'C018-01', N'ISREB - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C018-02', N'ISREB - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'5', N'28', N'C019-00', N'Régimen de Incorporación Fiscal'),
    (N'1', N'5', N'28', N'C019-01', N'RIF - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C019-02', N'RIF - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C019-03', N'RIF - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C020-00', N'Otros Incentivos Económicos'),
    (N'1', N'5', N'28', N'C020-01', N'OIE - Subsidios para Organismos Descentralizados Estatales. Ramo 11 - U006'),
    (N'1', N'5', N'28', N'C020-02', N'OIE - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 47 - U013'),
    (N'1', N'5', N'28', N'C020-03', N'OIE - Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral. Ramo 56 - U013'),
    (N'1', N'5', N'28', N'C020-04', N'OIE - Programa de Apoyos a la Cultura. Ramo 48 - S268'),
    (N'1', N'6', N'A4', N'X001-00', N'Recursos Estatales'),
    (N'1', N'7', N'A5', N'X001-00', N'Ingresos No Gubernamentales'),
    (N'1', N'7', N'A5', N'X002-00', N'Otros Recursos de Libre Disposición'),
    (N'2', N'5', N'04', N'E004-00', N'Servicios de Registro e Identificación de Población'),
    (N'2', N'5', N'04', N'U008-00', N'Subsidios para las acciones de búsqueda de Personas Desaparecidas y No Localizadas'),
    (N'2', N'5', N'08', N'S304-00', N'Pesca y Acuacultura Sustentable'),
    (N'2', N'5', N'09', N'E018-00', N'Servicios de Conservación y Operación de Caminos y Puentes de Cuota(CAPUFE)'),
    (N'2', N'5', N'09', N'K016-00', N'Infraestructura de carreteras y caminos'),
    (N'2', N'5', N'09', N'U005-00', N'Conectividad para el Bienestar'),
    (N'2', N'5', N'11', N'E022-00', N'Servicios de Educación Media Superior'),
    (N'2', N'5', N'11', N'E029-00', N'Servicios de Educación para Adultos (INEA)'),
    (N'2', N'5', N'11', N'M001-00', N'Actividades de Apoyo Administrativo'),
    (N'2', N'5', N'11', N'S243-00', N'Programa de Becas Elisa Acuña'),
    (N'2', N'5', N'11', N'S247-00', N'Programa para el Desarrollo Profesional Docente'),
    (N'2', N'5', N'11', N'S247-01', N'Programa para el Desarrollo Profesional Docente (Básica)'),
    (N'2', N'5', N'11', N'S247-02', N'Programa para el Desarrollo Profesional Docente ( Media Superior)'),
    (N'2', N'5', N'11', N'S247-03', N'Programa para el Desarrollo Profesional Docente (Superior)'),
    (N'2', N'5', N'11', N'S269-00', N'Programa de Cultura Física y Deporte'),
    (N'2', N'5', N'11', N'S298-00', N'Atención de Planteles Públicos de Educación Media Superior con estudiantes con discapacidad (PAPPEMS)'),
    (N'2', N'5', N'11', N'U006-00', N'Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-01', N'UNACH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-02', N'UNICACH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-03', N'UTS Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-04', N'UPCH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-05', N'UNICH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-06', N'CECyTECH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-07', N'COBACH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-08', N'ITSC Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-09', N'UPTap Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U006-10', N'ICATECH Subsidios para Organismos Descentralizados Estatales'),
    (N'2', N'5', N'11', N'U079-00', N'Expansión de la Educación Media Superior y Superior'),
    (N'2', N'5', N'11', N'U080-00', N'Apoyos a Centros y Organizaciones de Educación'),
    (N'2', N'5', N'11', N'U270-00', N'Programa Nacional de Inglés'),
    (N'2', N'5', N'11', N'U295-00', N'Fortalecimiento de los Servicios de Educación Especial (PFSEE)'),
    (N'2', N'5', N'11', N'U300-00', N'La Normal es Nuestra'),
    (N'2', N'5', N'11', N'U312-00', N'Expansión de la Educación Inicial'),
    (N'2', N'5', N'12', N'E031-00', N'Servicios de Atención a la Salud'),
    (N'2', N'5', N'12', N'E032-00', N'Servicios de Prevención Contra las Adicciones'),
    (N'2', N'5', N'12', N'E033-00', N'Servicios de Vacunación'),
    (N'2', N'5', N'12', N'E034-00', N'Servicios de Protección y Asistencia Social Integral'),
    (N'2', N'5', N'12', N'G012-00', N'Protección Contra Riesgos Sanitarios y Regulación Sanitaria en Establecimientos Médicos'),
    (N'2', N'5', N'12', N'P028-00', N'Política de prevención y control de enfermedades'),
    (N'2', N'5', N'12', N'P029-00', N'Política en Salud Materna Sexual y Reproductiva'),
    (N'2', N'5', N'12', N'Q008-00', N'Investigación, desarrollo tecnológico y formación en salud.'),
    (N'2', N'5', N'12', N'S039-00', N'Programa de Atención a Personas con Discapacidad'),
    (N'2', N'5', N'12', N'U012-00', N'Fortalecimiento de los Servicios Estatales de Salud'),
    (N'2', N'5', N'14', N'E040-00', N'Servicios de impartición y procuración de justicia laboral'),
    (N'2', N'5', N'14', N'S043-00', N'Programa de Apoyo al Empleo (PAE)'),
    (N'2', N'5', N'14', N'U100-00', N'Subsidios a las Entidades Federativas para la Implementación de la Reforma al Sistema de Justicia Laboral'),
    (N'2', N'5', N'15', N'U003-00', N'Programa de Modernización de los Registros públicos de la Propiedad y Catastro'),
    (N'2', N'5', N'16', N'Q010-00', N'Investigación y capacitación en cambio climático, sustentabilidad y crecimiento verde.'),
    (N'2', N'5', N'16', N'S219-00', N'Desarrollo Forestal Sustentable para el Bienestar'),
    (N'2', N'5', N'16', N'U074-00', N'Agua Potable, Drenaje y Tratamiento'),
    (N'2', N'5', N'16', N'U074-01', N'Agua Potable, Drenaje y Tratamiento (Urbano)'),
    (N'2', N'5', N'16', N'U074-02', N'Agua Potable, Drenaje y Tratamiento (Rural)'),
    (N'2', N'5', N'16', N'U074-03', N'Agua Potable, Drenaje y Tratamiento (Desinfección)'),
    (N'2', N'5', N'20', N'S287-00', N'Sembrando Vida'),
    (N'2', N'5', N'23', N'N004-00', N'Fondo de Prevención de Desastres Naturales (FOPREDEN)'),
    (N'2', N'5', N'23', N'U093-00', N'Fondo para Entidades Federativas y Municipios Productores de hidrocarburos'),
    (N'2', N'5', N'23', N'U116-00', N'Provisión para la Armonización Contable'),
    (N'2', N'5', N'33', N'I002-00', N'FASSA'),
    (N'2', N'5', N'33', N'I003-00', N'FAIS Entidades (FISE)'),
    (N'2', N'5', N'33', N'I003-01', N'FISE - Agua Potable, Drenaje y Tratamiento. Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I003-02', N'FISE - Agua Potable, Drenaje y Tratamiento (Urbano). Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I003-03', N'FISE - Agua Potable, Drenaje y Tratamiento (Rural). Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I003-04', N'FISE - Agua Potable, Drenaje y Tratamiento (Desinfección).Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I003-05', N'FISE - Programa Territorial para el Bienestar. Ramo 15 - S273'),
    (N'2', N'5', N'33', N'I003-06', N'FISE - Programa para el Bienestar de los Pueblos Indígenas. Ramo 47 - S249'),
    (N'2', N'5', N'33', N'I004-00', N'FAIS Municipal (FISM)'),
    (N'2', N'5', N'33', N'I005-00', N'FORTAMUN'),
    (N'2', N'5', N'33', N'I006-00', N'FAM Asistencia Social'),
    (N'2', N'5', N'33', N'I007-00', N'FAM Infraestructura Educativa Básica'),
    (N'2', N'5', N'33', N'I007-01', N'FAM Fideicomiso de Infraestructura Básica'),
    (N'2', N'5', N'33', N'I007-02', N'FAM Certificados de Infraestructura Básica'),
    (N'2', N'5', N'33', N'I008-00', N'FAM Infraestructura Educativa Media Superior y Superior'),
    (N'2', N'5', N'33', N'I008-01', N'FAM Infraestructura Educativa Media Superior'),
    (N'2', N'5', N'33', N'I008-02', N'FAM Infraestructura Educativa Superior'),
    (N'2', N'5', N'33', N'I008-1A', N'FAM Fideicomiso de Infraestructura Media Superior'),
    (N'2', N'5', N'33', N'I008-1B', N'FAM Certificados de Infraestructura Media Superior'),
    (N'2', N'5', N'33', N'I008-2A', N'FAM Fideicomiso de Infraestructura Superior'),
    (N'2', N'5', N'33', N'I008-2B', N'FAM Certificados de Infraestructura Superior'),
    (N'2', N'5', N'33', N'I009-00', N'FAETA Educación Tecnológica'),
    (N'2', N'5', N'33', N'I010-00', N'FAETA Educación de Adultos'),
    (N'2', N'5', N'33', N'I011-00', N'FASP'),
    (N'2', N'5', N'33', N'I012-00', N'FAFEF'),
    (N'2', N'5', N'33', N'I012-01', N'FAFEF Mantenimiento de Infraestructura'),
    (N'2', N'5', N'33', N'I012-02', N'FAFEF Programa de Mejoramiento Urbano (PMU)'),
    (N'2', N'5', N'33', N'I012-03', N'FAFEF Agua Potable, Drenaje y Tratamiento. Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I012-04', N'FAFEF Agua Potable, Drenaje y Tratamiento (Urbano). Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I012-05', N'FAFEF Agua Potable, Drenaje y Tratamiento (Rural). Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I012-06', N'FAFEF Agua Potable, Drenaje y Tratamiento (Desinfección).Ramo 16 – U074'),
    (N'2', N'5', N'33', N'I013-00', N'FONE Servicios Personales'),
    (N'2', N'5', N'33', N'I014-00', N'FONE Otros de Gasto Corriente'),
    (N'2', N'5', N'33', N'I015-00', N'FONE Gasto de Operación'),
    (N'2', N'5', N'33', N'I016-00', N'FONE Fondo de Compensación'),
    (N'2', N'5', N'33', N'I017-00', N'Fondo de Aportaciones para la Infraestructura Social de los Pueblos y Comunidades Indígenas y Afromexicanas (FAISPIAM)'),
    (N'2', N'5', N'36', N'E055-00', N'Servicios de Administración del Sistema Federal Penitenciario'),
    (N'2', N'5', N'36', N'N005-00', N'Coordinación del Sistema Nacional de Protección Civil y prevención de amenazas y desastres derivadas de alertas de riesgos.'),
    (N'2', N'5', N'36', N'U002-00', N'Fondo para el Fortalecimiento de las Instituciones de Seguridad Pública (FOFISP)'),
    (N'2', N'5', N'47', N'E031-00', N'Servicios de atención a la salud'),
    (N'2', N'5', N'47', N'S249-00', N'Programa para el Bienestar de los Pueblos Indígenas'),
    (N'2', N'5', N'47', N'U013-00', N'Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral'),
    (N'2', N'5', N'47', N'U200-00', N'Fortalecimiento a la Atención Médica'),
    (N'2', N'5', N'48', N'E062-00', N'Servicios de Desarrollo Cultural'),
    (N'2', N'5', N'48', N'E063-00', N'Servicios de Protección y Conservación del Patrimonio Cultural'),
    (N'2', N'5', N'48', N'S268-00', N'Programa de Apoyos a la Cultura'),
    (N'2', N'5', N'48', N'S320-00', N'Estímulos a la Creación Artística, Reconocimientos a las Trayectorias y Apoyo al Desarrollo de Proyectos Culturales'),
    (N'2', N'5', N'48', N'U283-00', N'Fomento al Cine Mexicano'),
    (N'2', N'5', N'54', N'P059-00', N'Política de Fortalecimiento de la Igualdad Sustantiva entre Mujeres y Hombres.'),
    (N'2', N'5', N'54', N'S319-00', N'Programa de Atención Integral para el Bienestar de las Mujeres'),
    (N'2', N'5', N'54', N'U012-00', N'Programa para la Prevención y Detección de las Violencias Feminicidas y la Atención de las Causas.'),
    (N'2', N'5', N'56', N'U013-00', N'Atención a la Salud y Medicamentos Gratuitos para la Población sin Seguridad Social Laboral'),
    (N'2', N'5', N'TY', N'Y001-00', N'PEMEX'),
    (N'2', N'6', N'A4', N'X001-00', N'Recursos Estatales'),
    (N'2', N'7', N'A6', N'X001-00', N'Otros Recursos de Transferencias Federales Etiquetadas');

-- Todos los tipos de recurso, fuentes y ramos deben existir
IF EXISTS (SELECT 1 FROM @pf p
           WHERE NOT EXISTS (SELECT 1 FROM dbo.cat_tiporecurso t WHERE t.Clave = p.TR)
              OR NOT EXISTS (SELECT 1 FROM dbo.cat_fuentefinanciamiento f WHERE f.Clave = p.FF)
              OR NOT EXISTS (SELECT 1 FROM dbo.cat_ramo r WHERE r.Clave = p.RA))
BEGIN
    SELECT p.* FROM @pf p
    WHERE NOT EXISTS (SELECT 1 FROM dbo.cat_tiporecurso t WHERE t.Clave = p.TR)
       OR NOT EXISTS (SELECT 1 FROM dbo.cat_fuentefinanciamiento f WHERE f.Clave = p.FF)
       OR NOT EXISTS (SELECT 1 FROM dbo.cat_ramo r WHERE r.Clave = p.RA);
    RAISERROR(N'Hay programas con tipo de recurso, fuente o ramo que no existen en los catálogos (ver la lista). No se cargó nada.', 16, 1);
    ROLLBACK TRANSACTION;
    RETURN;
END

;WITH fuente AS (
    SELECT p.TR + p.FF + p.RA + p.Clave AS ClaveCompuesta, p.Clave, p.Descripcion,
           (SELECT MIN(t.Id) FROM dbo.cat_tiporecurso t WHERE t.Clave = p.TR) AS TipoRecursoId,
           (SELECT MIN(f.Id) FROM dbo.cat_fuentefinanciamiento f WHERE f.Clave = p.FF) AS FuenteFinanciamientoId,
           (SELECT MIN(r.Id) FROM dbo.cat_ramo r WHERE r.Clave = p.RA) AS RamoId
    FROM @pf p
)
MERGE dbo.cat_programafondo AS d
USING fuente AS s
   ON d.Anio = @Anio AND d.ClaveCompuesta = s.ClaveCompuesta
WHEN MATCHED THEN UPDATE SET
     d.Clave = s.Clave, d.Descripcion = s.Descripcion, d.TipoRecursoId = s.TipoRecursoId,
     d.FuenteFinanciamientoId = s.FuenteFinanciamientoId, d.RamoId = s.RamoId, d.Activo = 1
WHEN NOT MATCHED BY TARGET THEN
     INSERT (Clave, Descripcion, TipoRecursoId, FuenteFinanciamientoId, RamoId, Anio, ClaveCompuesta, Activo)
     VALUES (s.Clave, s.Descripcion, s.TipoRecursoId, s.FuenteFinanciamientoId, s.RamoId, @Anio, s.ClaveCompuesta, 1);
PRINT CONCAT(N'Programas 2026 insertados o actualizados: ', @@ROWCOUNT);

-------------------------------------------------------------------------- 4. Borrar programas anteriores (2025)
UPDATE p SET p.ProgramaFondoId = NULL
FROM dbo.presupuestocalendarizado p
JOIN dbo.cat_programafondo c ON c.Id = p.ProgramaFondoId
WHERE c.Anio IS NULL;
PRINT CONCAT(N'Claves que apuntaban a programas anteriores (se llenan de nuevo al reprocesar): ', @@ROWCOUNT);

DELETE c FROM dbo.cat_programafondo c
WHERE c.Anio IS NULL
  AND NOT EXISTS (SELECT 1 FROM dbo.ministraciones m WHERE m.id_programa_fondo = c.Id);
PRINT CONCAT(N'Programas anteriores borrados: ', @@ROWCOUNT);

IF EXISTS (SELECT 1 FROM dbo.cat_programafondo WHERE Anio IS NULL)
BEGIN
    UPDATE dbo.cat_programafondo SET Activo = 0 WHERE Anio IS NULL;
    PRINT N'Algunos programas anteriores no se borraron porque los usan ministraciones; quedaron inactivos:';
    SELECT c.Id, c.Clave, c.Descripcion, COUNT(m.Id) AS Ministraciones
    FROM dbo.cat_programafondo c JOIN dbo.ministraciones m ON m.id_programa_fondo = c.Id
    WHERE c.Anio IS NULL GROUP BY c.Id, c.Clave, c.Descripcion;
END

-------------------------------------------------------------------------- 5. Cómo se busca el PF en 2026
UPDATE dbo.cat_estructuraclave
SET TablaCatalogo = N'cat_programafondo', ColumnaClave = N'ClaveCompuesta',
    ColumnaPadre = NULL, SegmentoPadre = NULL,
    SegmentosLlave = N'TR,FF,RA', ColumnaAnio = N'Anio', ColumnaFK = N'ProgramaFondoId'
WHERE Anio = @Anio AND Abreviatura = N'PF';
PRINT CONCAT(N'Estructura 2026 del segmento PF actualizada: ', @@ROWCOUNT);

COMMIT TRANSACTION;
GO

-- Llave única del catálogo por año
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_cat_programafondo_Anio_ClaveCompuesta')
    CREATE UNIQUE INDEX UX_cat_programafondo_Anio_ClaveCompuesta
        ON dbo.cat_programafondo (Anio, ClaveCompuesta) WHERE Anio IS NOT NULL AND ClaveCompuesta IS NOT NULL;
GO

-- La vista de estructura expone las columnas nuevas
CREATE OR ALTER VIEW dbo.vw_estructuraclave
AS
SELECT e.Id, e.Anio, e.Orden, e.Abreviatura, e.Nombre, e.Longitud,
       SUM(e.Longitud) OVER (PARTITION BY e.Anio ORDER BY e.Orden ROWS UNBOUNDED PRECEDING) - e.Longitud + 1 AS Posicion,
       SUM(e.Longitud) OVER (PARTITION BY e.Anio) AS LongitudClave,
       e.TablaCatalogo, e.ColumnaClave, e.ColumnaPadre, e.SegmentoPadre, e.ColumnaFK,
       e.SegmentosLlave, e.ColumnaAnio
FROM dbo.cat_estructuraclave e
WHERE e.Activo = 1;
GO

-------------------------------------------------------------------------- Comprobación
-- Programas fondo que usa el presupuesto 2026 y si ya están en el catálogo
SELECT tr.Valor + ff.Valor + ra.Valor + pf.Valor AS ClaveCompuesta,
       pf.Valor AS PF, ra.Valor AS Ramo, c.Descripcion, COUNT(*) AS Claves,
       CASE WHEN c.Id IS NULL THEN N'NO EXISTE' ELSE N'ok' END AS Estado
FROM dbo.presupuestocalendarizado p
JOIN dbo.presupuesto_segmentos pf ON pf.PresupuestoCalendarizadoId = p.Id AND pf.Abreviatura = N'PF'
JOIN dbo.presupuesto_segmentos ra ON ra.PresupuestoCalendarizadoId = p.Id AND ra.Abreviatura = N'RA'
JOIN dbo.presupuesto_segmentos ff ON ff.PresupuestoCalendarizadoId = p.Id AND ff.Abreviatura = N'FF'
JOIN dbo.presupuesto_segmentos tr ON tr.PresupuestoCalendarizadoId = p.Id AND tr.Abreviatura = N'TR'
LEFT JOIN dbo.cat_programafondo c ON c.Anio = 2026 AND c.ClaveCompuesta = tr.Valor + ff.Valor + ra.Valor + pf.Valor
WHERE p.Ejercicio = 2026
GROUP BY tr.Valor, ff.Valor, ra.Valor, pf.Valor, c.Descripcion, c.Id
ORDER BY Claves DESC;
PRINT N'Listo. Ahora en SIAP: Presupuesto > Reprocesar catálogos (2026).';
