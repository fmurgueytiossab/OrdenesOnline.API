using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline.Application.Services;

public sealed class GruposRepresentantesService(RepresentantesConfiguracionService configuration)
{
    private static GruposRepresentantesDTO Project(ConfiguracionRepresentantes c)
    {
        var groups=c.Grupos.ToDictionary(x=>x.GrupoId);var users=c.Usuarios.ToDictionary(x=>x.RepresentanteId);
        bool Enabled(int id)
        {
            HashSet<int> seen=[];
            for(int? current=id;current.HasValue;current=groups[current.Value].GrupoPadreId)
                if(!seen.Add(current.Value)||!groups.TryGetValue(current.Value,out var group)||!group.Activo)return false;
            return true;
        }
        return new(c.Revision,c.Grupos.OrderBy(x=>x.Nombre).Select(g=>new GrupoRepresentantesDetalleDTO(
            g.GrupoId,g.Nombre,g.GrupoPadreId,g.Activo,Enabled(g.GrupoId),g.PuedeConsultarTodosClientes,
            c.Miembros.Where(x=>x.GrupoId==g.GrupoId).OrderBy(x=>users[x.RepresentanteId].Nombre).Select(x=>new GrupoRepresentanteMiembroDTO(
                x.RepresentanteId,users[x.RepresentanteId].Nombre,users[x.RepresentanteId].CorreoCorporativo,
                users[x.RepresentanteId].Activo,x.Activo,x.IncluyeDescendientes,
                x.Activo&&users[x.RepresentanteId].Activo&&Enabled(g.GrupoId))).ToArray())).ToArray(),
            c.Usuarios.OrderBy(x=>x.Nombre).Select(x=>new GrupoRepresentantePersonaDTO(x.RepresentanteId,x.Nombre,x.CorreoCorporativo,x.Activo)).ToArray());
    }
    public async Task<GruposRepresentantesDTO> ReadAsync(int actorId,CancellationToken ct)=>
        Project(await configuration.AdminReadAsync(actorId,ct));
    public async Task<GruposRepresentantesDTO> CreateAsync(int actorId,GuardarGrupoRepresentantesRequest request,CancellationToken ct)=>
        Project(await configuration.ChangeAsync(actorId,GroupChange(0,request),ct));
    public async Task<GruposRepresentantesDTO> UpdateAsync(int actorId,int grupoId,GuardarGrupoRepresentantesRequest request,CancellationToken ct)
    {
        if(grupoId<=0)throw new RepresentantesBusinessException("Grupo invalido.");
        return Project(await configuration.ChangeAsync(actorId,GroupChange(grupoId,request),ct));
    }
    public async Task<GruposRepresentantesDTO> SaveMemberAsync(int actorId,int grupoId,int representanteId,GuardarMiembroGrupoRequest request,CancellationToken ct)
    {
        if(grupoId<=0||representanteId<=0)throw new RepresentantesBusinessException("Grupo o representante invalido.");
        return Project(await configuration.ChangeAsync(actorId,new(){Tipo="miembro",Id=grupoId,RepresentanteId=representanteId,
            Activo=request.Activo,IncluyeDescendientes=request.IncluyeDescendientes,Revision=request.Revision},ct));
    }
    private static CambioRepresentante GroupChange(int id,GuardarGrupoRepresentantesRequest request)=>new(){Tipo="grupo",Id=id,
        Nombre=request.Nombre.Trim(),GrupoPadreId=request.GrupoPadreId,Activo=request.Activo,
        PuedeConsultarTodosClientes=request.PuedeConsultarTodosClientes,Revision=request.Revision};
}
