using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SistemaCitas.Api.Infraestructura;

/// <summary>
/// La base gratuita de Azure se pausa cuando nadie la usa. La primera conexión la despierta, pero falla
/// con el error 40613 durante cerca de un minuto. Aquí se reintenta SOLO abrir la conexión: en ese momento
/// aún no se ha enviado ninguna orden, así que repetir no puede duplicar una cita.
/// </summary>
public class ConexionConReintentos : DbConnectionInterceptor
{
    // Errores pasajeros de Azure SQL. No incluye "la base no existe" (4060) ni "contraseña incorrecta" (18456):
    // reintentar no los arregla.
    private static readonly int[] Pasajeros = [40613, 40197, 40501, 49918, 49919, 49920, 10928, 10929, 42108, 42109];

    private static readonly SqlRetryLogicBaseProvider Reintentos =
        SqlConfigurableRetryFactory.CreateIncrementalRetryProvider(new SqlRetryLogicOption
        {
            NumberOfTries = 14, // Unos 100 segundos en total.
            DeltaTime = TimeSpan.FromSeconds(2),
            MaxTimeInterval = TimeSpan.FromSeconds(10),
            TransientErrors = Pasajeros
        });

    public override DbConnection ConnectionCreated(ConnectionCreatedEventData datos, DbConnection conexion)
    {
        if (conexion is SqlConnection sql) sql.RetryLogicProvider = Reintentos;
        return conexion;
    }
}
