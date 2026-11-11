using Microsoft.EntityFrameworkCore;
using System.Data;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;

namespace OrdenesOnline.Infrastructure.Repositories;

public sealed class OpersabRepresentantesRepository(OpersabDbContext db) : IOpersabRepresentantesRepository
{
    public async Task<T> ReadConsistentAsync<T>(Func<CancellationToken,Task<T>> action,CancellationToken ct)
    {
        // Solo lectura: mantener estable la titularidad/clasificacion mientras DATAWEB confirma.
        // No incluye preparacion/envio HTTP de DocuSign ni modifica OPERSAB.
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var result=await action(ct);await tx.CommitAsync(ct);return result;
    }
    // Tipos y longitudes comprobados en OPERSAB; no se agregan tablas a esa base.
    public async Task<IReadOnlyList<GestorCatalogoDTO>> GestoresAsync(CancellationToken ct)=>
        await db.Database.SqlQuery<GestorCatalogoDTO>($"SELECT DISTINCT RTRIM(gestor) Codigo,RTRIM(nombre) Nombre FROM dbo.gestor WHERE estado<>'9'").ToListAsync(ct);
    public async Task<string?> GestorClienteAsync(string cosabcli,CancellationToken ct)=>
        await db.Clientes.AsNoTracking().Where(x=>x.Cosabcli==cosabcli&&x.Estado!="9").Select(x=>x.Gestor).SingleOrDefaultAsync(ct);
    public async Task<InstrumentoRentaDTO> InstrumentoAsync(string instrumento,CancellationToken ct)
    {
        var values=await db.Valores.AsNoTracking().Where(x=>x.Mnemo==instrumento&&x.Estado!="9")
            .Select(x=>new {x.Mnemo,x.Tival}).Distinct().ToListAsync(ct);
        if(values.Count!=1)throw new RepresentantesBusinessException("El instrumento no existe, esta inactivo o tiene una clasificacion ambigua.",400);
        var v=values[0];var type=v.Tival.Trim();
        // Evidencia: sp_web_GetTenenciaRFxCliente y sp_web_GetTenenciaRVxCliente.
        var renta=type switch {"7" or "8" or "9" or "Q"=>"RF","1" or "2" or "E" or "M"=>"RV",_=>null};
        if(renta is null)throw new RepresentantesBusinessException($"El tipo de valor '{type}' no tiene una regla RV/RF validada para este flujo.",400);
        return new(v.Mnemo,type,renta);
    }
}
