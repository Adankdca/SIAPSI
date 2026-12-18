using System;
using System.Data;
using System.Linq;
using Dapper;
using System.Data.SqlClient;
using SIAP.Models;

namespace SIAP.Repositories
{
    /// <summary>
    /// Repositorio encargado de la gestión de sesión de usuarios y la bitácora de auditoría.
    /// Valida credenciales contra la base de datos y recupera los permisos de acceso (Roles/Accesos).
    /// </summary>
    public class UsuarioRepository
    {
        private readonly string _connectionString = System.Configuration.ConfigurationManager.ConnectionStrings["BDLOCALConnectionString"].ConnectionString;

        private IDbConnection DbConnection
        {
            get { return new SqlConnection(_connectionString); }
        }

        /// <summary>
        /// Valida si el usuario y la contraseña existen en la base de datos y si el usuario está Activo.
        /// Realiza un LEFT JOIN con la tabla de `usuarios_accesos` para traer todos los permisos 
        /// (VerDashboard, VerPresupuesto, etc.) que tiene habilitados.
        /// IMPORTANTE: La validación de la contraseña está implementada en texto plano para esta versión, 
        /// pero debe cambiarse a un sistema de HASH (ej. BCrypt) antes de salir a producción pública.
        /// </summary>
        /// <returns>Modelo de usuario con sus permisos, o NULL si las credenciales son inválidas.</returns>
        public Usuario ValidarCredenciales(string usuario, string password)
        {
            using (IDbConnection db = DbConnection)
            {
                // NOTA: Para producción real, se debe usar bcrypt u otro hash fuerte para comparar.
                // Como es una versión inicial, se asume que passwordHash = password.
                string query = @"
                    SELECT TOP 1
                        u.Id, 
                        u.Usuario AS Username, 
                        u.PasswordHash, 
                        u.NombreCompleto, 
                        u.Rol, 
                        u.Activo,
                        a.VerDashboard,
                        a.VerPresupuesto,
                        a.VerAdecuaciones,
                        a.VerMinistraciones,
                        a.VerCatalogos" + (TienePermisosNuevos(db) ? @",
                        a.VerCancelaciones,
                        a.CancelarAdecuaciones" : @",
                        a.VerMinistraciones AS VerCancelaciones") + @"
                    FROM usuarios u
                    LEFT JOIN usuarios_accesos a ON u.Id = a.UsuarioId
                    WHERE u.Usuario = @User AND u.PasswordHash = @Pass AND u.Activo = 1;
                ";

                var user = db.QueryFirstOrDefault<Usuario>(query, new { User = usuario, Pass = password });
                return user;
            }
        }
        
        /// <summary>
        /// Inserta un registro en la bitácora de auditoría (logs) de la base de datos.
        /// Muy útil para rastrear quién eliminó una ministración o quién aprobó una adecuación.
        /// </summary>
        /// <param name="usuarioId">ID del usuario que ejecutó la acción.</param>
        /// <param name="modulo">Nombre del módulo (ej. 'Ministraciones').</param>
        /// <param name="accion">Acción realizada (ej. 'DELETE', 'INSERT').</param>
        /// <param name="detalle">Texto descriptivo del movimiento (ej. 'Eliminó ministración ID 45').</param>
        /// <param name="entidad">Documento al que pertenece el movimiento (ADECUACION, MINISTRACION, CANCELACION...), para su historial.</param>
        /// <param name="entidadId">Id del documento.</param>
        /// <param name="documento">Número del documento (solicitud, folio, OM...).</param>
        public void RegistrarLog(int usuarioId, string modulo, string accion, string detalle, string entidad = null, int? entidadId = null, string documento = null)
        {
            using (IDbConnection db = DbConnection)
            {
                string ip = null;
                try { var ctx = System.Web.HttpContext.Current; ip = ctx == null ? null : ctx.Request.UserHostAddress; } catch { }
                if (TieneHistorial(db))
                {
                    db.Execute(@"
                        INSERT INTO bitacora_logs (UsuarioId, Modulo, Accion, Detalle, Fecha, Entidad, EntidadId, Documento, Ip)
                        VALUES (@User, @Mod, @Accion, @Detalle, GETDATE(), @Entidad, @EntidadId, @Documento, @Ip);",
                        new { User = usuarioId, Mod = modulo, Accion = accion, Detalle = detalle, Entidad = entidad, EntidadId = entidadId,
                              Documento = documento == null ? null : (documento.Length > 100 ? documento.Substring(0, 100) : documento), Ip = ip });
                    return;
                }
                string query = @"
                    INSERT INTO bitacora_logs (UsuarioId, Modulo, Accion, Detalle, Fecha)
                    VALUES (@User, @Mod, @Accion, @Detalle, GETDATE());
                ";
                db.Execute(query, new { User = usuarioId, Mod = modulo, Accion = accion, Detalle = detalle });
            }
        }

        /// <summary>Historial de un documento: quién hizo cada movimiento y cuándo, del más reciente al más antiguo.</summary>
        public System.Collections.Generic.List<LogEntry> Historial(string entidad, int entidadId)
        {
            using (IDbConnection db = DbConnection)
            {
                if (!TieneHistorial(db)) return new System.Collections.Generic.List<LogEntry>();
                return db.Query<LogEntry>(@"
                    SELECT b.Id, b.UsuarioId, ISNULL(u.NombreCompleto, u.Usuario) AS NombreUsuario, b.Modulo, b.Accion, b.Detalle, b.Fecha,
                           b.Entidad, b.EntidadId, b.Documento, b.Ip
                    FROM bitacora_logs b
                    LEFT JOIN usuarios u ON b.UsuarioId = u.Id
                    WHERE b.Entidad = @entidad AND b.EntidadId = @entidadId
                    ORDER BY b.Fecha DESC, b.Id DESC;", new { entidad, entidadId }).ToList();
            }
        }

        // Columnas del script 18: si aún no se ejecuta, la bitácora y el login siguen funcionando como antes.
        private static bool? _tieneHistorial, _tienePermisos;
        private static bool TieneHistorial(IDbConnection db)
        {
            if (_tieneHistorial != true) _tieneHistorial = db.ExecuteScalar<int>("SELECT CASE WHEN COL_LENGTH('dbo.bitacora_logs', 'EntidadId') IS NULL THEN 0 ELSE 1 END") == 1;
            return _tieneHistorial.Value;
        }
        private static bool TienePermisosNuevos(IDbConnection db)
        {
            if (_tienePermisos != true) _tienePermisos = db.ExecuteScalar<int>("SELECT CASE WHEN COL_LENGTH('dbo.usuarios_accesos', 'CancelarAdecuaciones') IS NULL THEN 0 ELSE 1 END") == 1;
            return _tienePermisos.Value;
        }
        internal static bool PermisosNuevos()
        {
            using (IDbConnection db = new SqlConnection(System.Configuration.ConfigurationManager.ConnectionStrings["BDLOCALConnectionString"].ConnectionString))
                return TienePermisosNuevos(db);
        }

        public System.Collections.Generic.List<LogEntry> ObtenerLogs()
        {
            using (IDbConnection db = DbConnection)
            {
                string query = @"
                    SELECT 
                        b.Id,
                        b.UsuarioId,
                        u.NombreCompleto AS NombreUsuario,
                        b.Modulo,
                        b.Accion,
                        b.Detalle,
                        b.Fecha
                    FROM bitacora_logs b
                    LEFT JOIN usuarios u ON b.UsuarioId = u.Id
                    ORDER BY b.Fecha DESC;
                ";
                return db.Query<LogEntry>(query).ToList();
            }
        }
    }
}
