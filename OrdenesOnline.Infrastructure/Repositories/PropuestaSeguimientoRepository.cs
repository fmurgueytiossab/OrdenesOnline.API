using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class PropuestaSeguimientoRepository : IPropuestaSeguimientoRepository
{
    private readonly AppDbContext _appContext;
    private readonly IRepresentanteClientScopeRepository _clientScopeRepository;

    public PropuestaSeguimientoRepository(
        AppDbContext appContext,
        IRepresentanteClientScopeRepository clientScopeRepository)
    {
        _appContext = appContext;
        _clientScopeRepository = clientScopeRepository;
    }

    public async Task<MarcarPropuestaIngresadaStatus> MarkEnteredAsync(
        int representanteId, int propuestaId, CancellationToken cancellationToken = default)
    {
        var scope = await _clientScopeRepository.GetAsync(representanteId, cancellationToken);
        if (!scope.RepresentanteExiste) return MarcarPropuestaIngresadaStatus.RepresentanteNotFound;
        var proposal = await _appContext.Propuestas.AsNoTracking()
            .Where(p => p.PropuestaId == propuestaId)
            .Select(p => new { p.Cosabcli, p.Estado,p.ResponsableOperacionRepresentanteId }).SingleOrDefaultAsync(cancellationToken);
        if (proposal is null || proposal.ResponsableOperacionRepresentanteId!=representanteId)
            return MarcarPropuestaIngresadaStatus.NotFound;
        // Reintentar una solicitud ya aplicada no cambia la propuesta ni duplica acciones.
        if (proposal.Estado == PropuestaEstados.Ingresado) return MarcarPropuestaIngresadaStatus.Success;

        // La condicion y el cambio son una sola operacion: no basta con el estado recibido del navegador.
        var changed = await _appContext.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE p SET Estado={PropuestaEstados.Ingresado}, IngresadoPorRepresentanteId={representanteId}, FechaIngresoUtc=SYSUTCDATETIME() FROM dbo.propuesta p
            WHERE p.PropuestaId={propuestaId} AND p.Cosabcli={proposal.Cosabcli} AND p.Estado={PropuestaEstados.Aceptado}
              AND p.ResponsableOperacionRepresentanteId={representanteId}
              AND EXISTS (
                SELECT 1 FROM dbo.PropuestaDocuSign d
                WHERE d.PropuestaId=p.PropuestaId AND d.EsVigente=1 AND d.EstadoSobre='completed'
                  AND d.FirmasRequeridas IN (1,2,3)
                  AND (SELECT COUNT(*) FROM dbo.PropuestaDocuSignFirmante f
                       WHERE f.PropuestaDocuSignId=d.PropuestaDocuSignId)=d.FirmasRequeridas
                  AND (SELECT COUNT(*) FROM dbo.PropuestaDocuSignFirmante f
                       WHERE f.PropuestaDocuSignId=d.PropuestaDocuSignId AND f.EstadoFirmante='completed')=d.FirmasRequeridas)
            """, cancellationToken);
        if (changed > 0) return MarcarPropuestaIngresadaStatus.Success;
        // Una segunda solicitud concurrente puede haber realizado la transicion.
        return await _appContext.Propuestas.AsNoTracking()
            .AnyAsync(p => p.PropuestaId == propuestaId && p.ResponsableOperacionRepresentanteId==representanteId
                && p.Estado == PropuestaEstados.Ingresado, cancellationToken)
            ? MarcarPropuestaIngresadaStatus.Success : MarcarPropuestaIngresadaStatus.NotSigned;
    }

    public async Task<PropuestaSeguimientoSnapshot> GetAsync(
        int representanteId,
        CancellationToken cancellationToken = default)
    {
        var representante = await _appContext.Representantes.AsNoTracking()
            .Where(r => r.RepresentanteId == representanteId && r.Activo)
            .Select(r => new { r.Nombre, r.CorreoCorporativo })
            .SingleOrDefaultAsync(cancellationToken);
        if (representante is null)
            return new(false, []);

        var (start, end) = PropuestaTrackingDay.GetUtcRange(DateTimeOffset.UtcNow);
        // Las propuestas anteriores a los roles guardaban el nombre y correo del creador.
        var proposals = await _appContext.Propuestas.AsNoTracking()
            .Where(p => p.FechaRegistro >= start && p.FechaRegistro < end
                && (p.CreadoPorRepresentanteId == representanteId
                    || p.ResponsableOperacionRepresentanteId == representanteId
                    || p.TitularRepresentanteId == representanteId
                    || (p.CreadoPorRepresentanteId == null && p.ResponsableOrdenRepresentanteId == null
                        && p.ResponsableOperacionRepresentanteId == null
                        && p.CorreoCorporativo == representante.CorreoCorporativo
                        && p.NombreOperador == representante.Nombre)))
            .ToListAsync(cancellationToken);

        var firmas = new Dictionary<int, PropuestaFirmaSeguimiento>();
        foreach (var ids in proposals.Select(p => p.PropuestaId).Chunk(500))
        {
            var batch = await _appContext.Database.SqlQuery<PropuestaFirmaSeguimiento>($"""
                SELECT d.PropuestaId,d.EstadoSobre,CAST(d.FirmasRequeridas AS int) AS FirmasRequeridas,
                    (SELECT COUNT(*) FROM dbo.PropuestaDocuSignFirmante f
                     WHERE f.PropuestaDocuSignId=d.PropuestaDocuSignId AND f.EstadoFirmante='completed') AS FirmasCompletadas,
                    (SELECT COUNT(*) FROM dbo.PropuestaDocuSignFirmante f
                     WHERE f.PropuestaDocuSignId=d.PropuestaDocuSignId) AS TotalFirmantes
                FROM dbo.PropuestaDocuSign d WHERE d.EsVigente=1
                """).Where(f => ids.Contains(f.PropuestaId)).ToListAsync(cancellationToken);
            foreach (var firma in batch) firmas[firma.PropuestaId] = firma;
        }
        var names = new Dictionary<int, string>();
        var involvedIds = proposals.SelectMany(p => new[]
            {
                p.CreadoPorRepresentanteId, p.ResponsableOperacionRepresentanteId,
                p.IngresadoPorRepresentanteId, p.CanceladoPorRepresentanteId
            })
            .OfType<int>().Distinct();
        foreach(var ids in involvedIds.Chunk(500))
        {
            // Conservar la visualizacion del asignado aunque su cuenta este inactiva.
            var users = await _appContext.Representantes.AsNoTracking().Where(u=>ids.Contains(u.RepresentanteId))
                .Select(u=>new {u.RepresentanteId,u.Nombre}).ToListAsync(cancellationToken);
            foreach(var user in users) names[user.RepresentanteId]=user.Nombre;
        }
        return new(true, proposals, firmas, NombresRepresentantes: names);
    }

    public async Task<CancelarPropuestaStatus> CancelarAsync(int representanteId, int propuestaId,
        Func<SobreParaCancelar, CancellationToken, Task> cancelarSobre, CancellationToken cancellationToken)
    {
        // El bloqueo de la propuesta serializa cancelación, envío e ingreso del mismo registro.
        await using var transaction = await _appContext.Database.BeginTransactionAsync(cancellationToken);
        var propuesta = await _appContext.Propuestas.FromSqlInterpolated($"""
            SELECT p.* FROM dbo.Propuesta p WITH (UPDLOCK,HOLDLOCK) WHERE p.PropuestaId={propuestaId}
            """)
            .Where(p => _appContext.Representantes.Any(r => r.RepresentanteId == representanteId && r.Activo
                && (p.CreadoPorRepresentanteId == representanteId || p.TitularRepresentanteId == representanteId
                    || p.ResponsableOperacionRepresentanteId == representanteId
                    || (p.CreadoPorRepresentanteId == null && p.ResponsableOrdenRepresentanteId == null
                        && p.ResponsableOperacionRepresentanteId == null && p.CorreoCorporativo == r.CorreoCorporativo
                        && p.NombreOperador == r.Nombre))))
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        if (propuesta is null) return CancelarPropuestaStatus.NotFound;
        if (propuesta.Estado == PropuestaEstados.Cancelado) return CancelarPropuestaStatus.Success;
        if (propuesta.Estado is not (PropuestaEstados.Pendiente or PropuestaEstados.Aceptado or PropuestaEstados.Ingresado))
            return CancelarPropuestaStatus.NoCancelable;

        var sobre = await _appContext.Database.SqlQuery<SobreParaCancelar>($"""
            SELECT EnvelopeId,AccountId,EstadoSobre FROM dbo.PropuestaDocuSign
            WHERE PropuestaId={propuestaId} AND EsVigente=1
            """).SingleOrDefaultAsync(cancellationToken);
        if (sobre is not null) await cancelarSobre(sobre, cancellationToken);
        // Una vez confirmada la anulación externa, completar el registro aunque se cierre la pantalla.
        await _appContext.Propuestas.Where(p => p.PropuestaId == propuestaId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.Estado, PropuestaEstados.Cancelado)
                .SetProperty(p => p.CanceladoPorRepresentanteId, (int?)representanteId), CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
        return CancelarPropuestaStatus.Success;
    }
}
