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
        var scope = await _clientScopeRepository.GetAsync(representanteId, cancellationToken);
        if (!scope.RepresentanteExiste)
            return new(scope.RepresentanteExiste, []);

        var (start, end) = PropuestaTrackingDay.GetUtcRange(DateTimeOffset.UtcNow);
        var proposals = new Dictionary<int, Propuesta>();
        // La creacion y la asignacion dan acceso a esa propuesta, sin ampliar la cartera del usuario.
        var assigned=await _appContext.Propuestas.AsNoTracking().Where(p=>p.FechaRegistro>=start&&p.FechaRegistro<end
            && (p.CreadoPorRepresentanteId==representanteId||p.ResponsableOperacionRepresentanteId==representanteId))
            .ToListAsync(cancellationToken);
        foreach(var proposal in assigned)proposals[proposal.PropuestaId]=proposal;
        foreach (var clients in scope.Cosabcli.Chunk(500))
        {
            var batch = await _appContext.Propuestas.AsNoTracking()
                .Where(p => p.FechaRegistro >= start && p.FechaRegistro < end
                    && clients.Contains(p.Cosabcli))
                .ToListAsync(cancellationToken);
            foreach (var proposal in batch) proposals[proposal.PropuestaId] = proposal;
        }

        var firmas = new Dictionary<int, PropuestaFirmaSeguimiento>();
        foreach (var ids in proposals.Keys.Chunk(500))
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
        var visible=proposals.Values.Where(p=>PropuestaIngresoPolicy.CumpleEtapaDeIngreso(representanteId,p,firmas.GetValueOrDefault(p.PropuestaId))).ToList();
        var names = new Dictionary<int,string>();
        var involvedIds=visible.SelectMany(p=>new[]{p.ResponsableOperacionRepresentanteId,p.IngresadoPorRepresentanteId})
            .Where(id=>id.HasValue).Select(id=>id!.Value).Distinct();
        foreach(var ids in involvedIds.Chunk(500))
        {
            // Conservar la visualizacion del asignado aunque su cuenta este inactiva.
            var users = await _appContext.Representantes.AsNoTracking().Where(u=>ids.Contains(u.RepresentanteId))
                .Select(u=>new {u.RepresentanteId,u.Nombre}).ToListAsync(cancellationToken);
            foreach(var user in users) names[user.RepresentanteId]=user.Nombre;
        }
        return new(true, visible, firmas, scope.CosabcliIngresar,names,names);
    }
}
