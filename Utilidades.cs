using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace WEB_SERVICE_RICHIGER
{
    public static class Utilidades
    {
        public const string ConnectionStringRichiger =
            "Data Source=SRV-PLM-01;Initial Catalog=procesosProductivos;User Id=infodba;Password=infodba;TrustServerCertificate=True;";

        public const string ConnectionStringDescar =
            "Data Source=PC-01\\SQLEXPRESS;Initial Catalog=RichigerBOP;Integrated Security=True;TrustServerCertificate=True;";

        public static string ConnectionString { get; set; } = ConnectionStringRichiger;

        public const string TablaItemsMbom = "ItemsMBOM";

        public static string LogFolder { get; set; } = @"C:\Richiger";
        public static string LogFileName { get; set; } = "log.txt";

        public static string LogPath => Path.Combine(LogFolder, LogFileName);

        public static void EscribirEnLog(string mensaje)
        {
            // Asegurarse de que el directorio exista
            if (!Directory.Exists(LogFolder))
            {
                Directory.CreateDirectory(LogFolder);
            }

            File.AppendAllText(LogPath, $"{DateTime.Now} - {mensaje}{Environment.NewLine}");
        }

        // -----------------------------------------------------------------------------------------
        // Normaliza un codigo de proceso raiz (Process.catalogueId) que se va a mandar como
        // "producto" a Protheus (usado por SG1 BOP y SG2/SH3):
        //   - "RP-xxxxxx" -> "R-xxxxxx" (caso especial, no consulta ItemsMBOM)
        //   - "P-xxxxxx"  -> se busca "xxxxxx" en ItemsMBOM:
        //         * si el subType es "Ric4_Pieza"  -> queda "xxxxxx" (sin prefijo)
        //         * si no es pieza (o no coincide)  -> "M-xxxxxx"
        //   - Cualquier otro caso -> se deja igual, sin tocar
        // -----------------------------------------------------------------------------------------
        public static string NormalizarCodigoDeProceso(string rootProcessIdRaw)
        {
            if (string.IsNullOrEmpty(rootProcessIdRaw))
                return rootProcessIdRaw;

            if (rootProcessIdRaw.StartsWith("RP-", StringComparison.OrdinalIgnoreCase))
                return "R-" + rootProcessIdRaw.Substring(3);

            if (!rootProcessIdRaw.StartsWith("P-", StringComparison.OrdinalIgnoreCase))
                return rootProcessIdRaw;

            string codigoSinPrefijo = rootProcessIdRaw.Substring(2);
            bool esPieza = EsPiezaEnItemsMbom(codigoSinPrefijo);

            return esPieza ? codigoSinPrefijo : "M-" + codigoSinPrefijo;
        }

        // Consulta ItemsMBOM: true si el codigo coincide con un productId "Ric4_Pieza" o si no coincide
        // con ningun productId (no hay informacion para negarlo). false solo si coincide y NO es pieza.
        public static bool EsPiezaEnItemsMbom(string codigo)
        {
            try
            {
                using (SqlConnection conn = new SqlConnection(ConnectionString))
                {
                    conn.Open();

                    string sql = $@"SELECT TOP 1 subType
FROM [dbo].[{TablaItemsMbom}]
WHERE (
    CASE
        WHEN productId LIKE 'M-%' OR productId LIKE 'P-%' THEN SUBSTRING(productId, 3, LEN(productId))
        ELSE productId
    END
) = @codigo;";

                    using (SqlCommand cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@codigo", codigo);
                        object resultado = cmd.ExecuteScalar();

                        if (resultado == null || resultado == DBNull.Value)
                            return true;

                        string subType = resultado.ToString();
                        return string.Equals(subType, "Ric4_Pieza", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception ex)
            {
                EscribirEnLog($"[ItemsMBOM] EXCEPCIÓN consultando {TablaItemsMbom} para {codigo}: {ex.Message}");
                return true;
            }
        }

        // Consulta ItemsMBOM: true si el productId coincide y su MigraHijos es "no" (case-insensitive).
        // false si no coincide con ningun productId, si MigraHijos es otro valor, o si hay un error.
        public static bool DebeOmitirEstructuraPorMigraHijos(string codigoPadre)
        {
            if (string.IsNullOrEmpty(codigoPadre))
                return false;

            try
            {
                using (SqlConnection conn = new SqlConnection(ConnectionString))
                {
                    conn.Open();

                    string sql = $@"SELECT TOP 1 MigraHijos
FROM [dbo].[{TablaItemsMbom}]
WHERE productId = @codigo;";

                    using (SqlCommand cmd = new SqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@codigo", codigoPadre);
                        object resultado = cmd.ExecuteScalar();

                        if (resultado == null || resultado == DBNull.Value)
                            return false;

                        string migraHijos = resultado.ToString().Trim();
                        return string.Equals(migraHijos, "no", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception ex)
            {
                EscribirEnLog($"[ItemsMBOM] EXCEPCIÓN consultando MigraHijos para {codigoPadre}: {ex.Message}");
                return false;
            }
        }
    }
}
