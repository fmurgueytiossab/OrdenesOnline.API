using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class SaldoClienteBvlRepository(OpersabContactosDbContext db) : ISaldoClienteBvlRepository
{
    public Task<SaldosClienteBvlDTO?> ConsultarSaldosAsync(string cosabcli, DateOnly fecha, CancellationToken ct) =>
        db.Database.SqlQuery<SaldosClienteBvlDTO>($"""
            SELECT
                CASE WHEN c.cosabcli IN (p.codcp1, p.codcp2, '095500', '095600', 'S80061')
                    THEN CAST(0 AS decimal(18,2)) ELSE dbo.fn_getSaldoCta(p.cia, {fecha}, c.cosabcli, '01') END AS Soles,
                CASE WHEN c.cosabcli IN (p.codcp1, p.codcp2, '095500', '095600', 'S80061')
                    THEN CAST(0 AS decimal(18,2)) ELSE dbo.fn_getSaldoCta(p.cia, {fecha}, c.cosabcli, '02') END AS Dolares,
                {fecha} AS FechaCorte
            FROM dbo.parini p
            CROSS JOIN dbo.clientes c
            WHERE p.cia = '019' AND c.cosabcli = CAST({cosabcli} AS varchar(6)) AND c.estado <> '9'
            """).SingleOrDefaultAsync(ct);

    public async Task<TenenciaClienteBvlRegistro?> ConsultarTenenciaAsync(string cosabcli, string instrumento,
        DateOnly fecha, CancellationToken ct)
    {
        // Una sola consulta mantiene el corte de movval y las ejecuciones en la misma lectura de OPERSAB.
        // La base reproduce dbn_tendisp de los dos informes, acotada al valor y la custodia CAVALI.
        var resultados = await db.Database.SqlQuery<TenenciaClienteBvlRegistro>($"""
            WITH Instrumentos AS (
                SELECT TOP (2) v.cosabval, c.cosabcli, CAST(CASE WHEN v.tival IN ('8','9') THEN 1 ELSE 0 END AS bit) EsBono
                FROM dbo.valores v CROSS JOIN dbo.clientes c
                WHERE v.mnemo = CAST({instrumento} AS varchar(15)) AND v.comer = '01'
                  AND v.tival IN ('1','2','8','9') AND v.estado <> '9'
                  AND c.cosabcli = CAST({cosabcli} AS varchar(6)) AND c.estado <> '9'
            ), Ejecuciones AS (
                SELECT e.cosabval, e.cosabcli, e.nuope, e.itemord, e.fg_cv,
                    CAST(SUM(e.qt_ejec) AS decimal(28,6)) AS Cantidad
                FROM dbo.elex_rueda_2_tmp e
                JOIN Instrumentos i ON i.cosabval = e.cosabval AND i.cosabcli = e.cosabcli
                WHERE e.cia = '019' AND e.fch_ejec = {fecha} AND e.tipo_reg = 'O' AND e.estado <> '9'
                  AND e.qt_ejec > 0 AND e.fg_cv IN ('C','V')
                  AND e.estado_elex NOT IN ('CC','CN','CA','CS') AND e.fg_origen <> 'M'
                GROUP BY e.cosabval, e.cosabcli, e.nuope, e.itemord, e.fg_cv
            ), Pendientes AS (
                SELECT e.cosabval, e.fg_cv,
                    CASE WHEN e.Cantidad > ingresado.Cantidad THEN e.Cantidad - ingresado.Cantidad ELSE 0 END AS Cantidad
                FROM Ejecuciones e
                JOIN Instrumentos i ON i.cosabval = e.cosabval AND i.cosabcli = e.cosabcli
                CROSS APPLY (
                    SELECT CAST(COALESCE(SUM(a.qtacc), 0) AS decimal(28,6)) AS Cantidad
                    FROM dbo.asignacion a
                    WHERE a.cia = '019' AND a.fchope = {fecha} AND a.nuope = e.nuope
                      AND a.itemord = e.itemord AND a.fg_cv = e.fg_cv AND a.cosabcli = e.cosabcli AND a.cosabval = e.cosabval
                      AND a.comer = '01' AND a.estado <> '9' AND a.nupol <> ''
                      AND EXISTS (
                          SELECT 1 FROM dbo.movval m JOIN dbo.trnval t ON t.trn = m.trnval
                          WHERE m.cia = a.cia AND m.comer = a.comer AND m.nupol = a.nupol
                            AND m.cosabcli = a.cosabcli AND m.cosabval = a.cosabval AND m.fchope <= {fecha}
                            AND m.estado <> '9' AND m.monto <> 0
                            AND (t.titrn = 'M' OR (i.EsBono = 1 AND t.titrn = 'E'))
                      )
                ) ingresado
            )
            SELECT i.EsBono,
                CAST(CASE WHEN base.Filas = 0 OR (i.EsBono = 1 AND nominal.Total = 0) THEN 0
                    ELSE nominal.Total + restricciones.Reporte + restricciones.Retenida + restricciones.Prestamo
                    END AS decimal(28,6)) AS TenenciaBase,
                CAST(COALESCE(ajuste.Compras, 0) AS decimal(28,6)) AS ComprasPendientes,
                CAST(COALESCE(ajuste.Ventas, 0) AS decimal(28,6)) AS VentasPendientes
            FROM Instrumentos i
            CROSS APPLY (
                SELECT COUNT(*) AS Filas,
                    CAST(COALESCE(SUM(CASE WHEN t.titrn = 'M' THEN m.monto ELSE 0 END), 0) AS decimal(28,6)) AS Acciones,
                    CAST(COALESCE(SUM(CASE WHEN t.titrn IN ('M','E') THEN m.monto ELSE 0 END), 0) AS decimal(28,6)) AS Bonos
                FROM dbo.movval m JOIN dbo.trnval t ON t.trn = m.trnval
                WHERE m.cia = '019' AND m.cosabcli = i.cosabcli AND m.comer = '01'
                  AND m.cosabval = i.cosabval AND m.fchope <= {fecha} AND m.estado <> '9'
            ) base
            CROSS APPLY (SELECT CASE WHEN i.EsBono = 1 THEN base.Bonos ELSE base.Acciones END AS Total) nominal
            CROSS APPLY (
                SELECT
                    CAST(COALESCE(SUM(CASE WHEN t.titrn IN ('R','L') THEN m.monto ELSE 0 END), 0) AS decimal(18,2)) AS Reporte,
                    CAST(COALESCE(SUM(CASE WHEN t.titrn NOT IN ('B','R','M','L','E') THEN m.monto ELSE 0 END), 0) AS decimal(18,2)) AS Retenida,
                    CAST(COALESCE(SUM(CASE WHEN t.titrn = 'B' THEN m.monto ELSE 0 END), 0) AS decimal(18,2)) AS Prestamo
                FROM dbo.movval m JOIN dbo.trnval t ON t.trn = m.trnval
                WHERE m.cia = '019' AND m.cosabcli = i.cosabcli AND m.comer = '01'
                  -- Las tres funciones de los informes reciben cosabval en varchar(5).
                  AND m.cosabval = CAST(i.cosabval AS varchar(5)) AND m.fchope <= {fecha} AND m.estado <> '9'
            ) restricciones
            CROSS APPLY (
                SELECT SUM(CASE WHEN p.fg_cv = 'C' THEN p.Cantidad ELSE 0 END) AS Compras,
                       SUM(CASE WHEN p.fg_cv = 'V' THEN p.Cantidad ELSE 0 END) AS Ventas
                FROM Pendientes p
                WHERE p.cosabval = i.cosabval
            ) ajuste
            """).ToListAsync(ct);
        return resultados.Count == 1 ? resultados[0] : null;
    }
}
