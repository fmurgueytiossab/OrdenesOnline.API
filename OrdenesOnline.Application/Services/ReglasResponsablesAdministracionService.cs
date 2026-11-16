using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline.Application.Services;

public sealed class ReglasResponsablesAdministracionService(RepresentantesConfiguracionService configuration,TimeProvider clock)
{
    private ReglasResponsablesAdministracionDTO Project(ConfiguracionRepresentantes c)
    {
        var now=clock.GetUtcNow().UtcDateTime;
        var users=c.Usuarios.ToDictionary(x=>x.RepresentanteId,x=>new ResponsableAdministracionDTO(x.RepresentanteId,x.Nombre,x.CorreoCorporativo,x.Activo,
            x.Activo&&!c.Ausencias.Any(a=>a.RepresentanteId==x.RepresentanteId&&!a.Cancelada&&a.DesdeUtc<=now&&now<a.HastaUtc)));
        var options=c.Opciones.ToLookup(x=>x.ReglaId);
        return new(c.Revision,users.Values.OrderBy(x=>x.Nombre).ToArray(),
            c.Reglas.OrderBy(x=>users[x.TitularRepresentanteId].Nombre).ThenBy(x=>x.TipoRenta).ThenBy(x=>x.Accion).ThenByDescending(x=>x.ReglaId)
            .Select(x=>new ReglaResponsableAdministracionDTO(x.ReglaId,x.TitularRepresentanteId,users[x.TitularRepresentanteId].Nombre,
                x.TipoRenta,x.Accion,x.ModoResolucion,x.Activo,
                options[x.ReglaId].Select(o=>users[o.ResponsableRepresentanteId]).OrderBy(o=>o.Nombre).ToArray(),
                x.ModificadoPorId,users[x.ModificadoPorId].Nombre,new DateTimeOffset(DateTime.SpecifyKind(x.FechaModificacionUtc,DateTimeKind.Utc)))).ToArray());
    }
    public async Task<ReglasResponsablesAdministracionDTO> ReadAsync(int actorId,CancellationToken ct)=>
        Project(await configuration.AdminReadAsync(actorId,ct));
    public async Task<ReglasResponsablesAdministracionDTO> SaveAsync(int actorId,int titularId,string renta,string accion,GuardarReglaResponsableRequest request,CancellationToken ct)
    {
        if(titularId<=0)throw new RepresentantesBusinessException("Titular invalido.");
        return Project(await configuration.ChangeAsync(actorId,new(){Tipo="regla",RepresentanteId=titularId,TipoRenta=renta,Accion=accion,
            Revision=request.Revision,ModoResolucion=request.ModoResolucion,Opciones=request.Opciones,Activo=request.Activo},ct));
    }
}
