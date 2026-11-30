using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline.Domain.entities;

public sealed record AccesoRepresentantes(IReadOnlySet<int> Consulta,IReadOnlySet<int> Crear,IReadOnlySet<int> Ingresar,bool ConsultaGlobalClientes=false,
    bool TieneGrupoActivo=false)
{
    public bool PuedeCrearSinGestor(int actorId) => ConsultaGlobalClientes && Crear.Contains(actorId);
}
public static class CarteraPolicy
{
    public const string GrupoRequerido = "Para enviar una propuesta debes pertenecer al menos a un grupo activo y habilitado.";
    public static AccesoRepresentantes Resolve(ConfiguracionRepresentantes c,int actorId)
    {
        var actor=c.Usuarios.SingleOrDefault(x=>x.RepresentanteId==actorId&&x.Activo);
        HashSet<int> consulta=[],crear=[],ingresar=[];
        if(actor is null)return new(consulta,crear,ingresar);
        consulta.Add(actorId);
        ingresar.Add(actorId);
        var groups=c.Grupos.ToDictionary(x=>x.GrupoId);
        bool Enabled(int id)
        {
            HashSet<int> seen=[];
            for(int? next=id;next.HasValue;next=groups[next.Value].GrupoPadreId)
                if(!seen.Add(next.Value)||!groups.TryGetValue(next.Value,out var g)||!g.Activo)return false;
            return true;
        }
        var enabled=groups.Keys.Where(Enabled).ToHashSet();
        var memberships=c.Miembros.Where(x=>x.Activo&&x.RepresentanteId==actorId&&enabled.Contains(x.GrupoId)).ToArray();
        if(memberships.Length>0)crear.Add(actorId);
        var activeUsers=c.Usuarios.Where(x=>x.Activo).Select(x=>x.RepresentanteId).ToHashSet();
        var global=c.Miembros.Any(x=>x.Activo&&x.RepresentanteId==actorId&&enabled.Contains(x.GrupoId)&&groups[x.GrupoId].PuedeConsultarTodosClientes);
        if(global)consulta.UnionWith(activeUsers);
        foreach(var membership in memberships)
        {
            HashSet<int> selected=[membership.GrupoId];
            if(membership.IncluyeDescendientes)
            {
                var queue=new Queue<int>(selected);
                while(queue.TryDequeue(out var parent))
                    foreach(var g in c.Grupos.Where(x=>x.GrupoPadreId==parent&&enabled.Contains(x.GrupoId)))
                        if(selected.Add(g.GrupoId))queue.Enqueue(g.GrupoId);
            }
            // Solo carteras propias de los miembros; no se propagan sus accesos a otros grupos.
            var people=c.Miembros.Where(x=>x.Activo&&selected.Contains(x.GrupoId)&&activeUsers.Contains(x.RepresentanteId)).Select(x=>x.RepresentanteId);
            foreach(var id in people)
            {
                consulta.Add(id);
                // Master amplia la consulta; los grupos ordinarios comparten tambien las operaciones.
                if(!groups[membership.GrupoId].PuedeConsultarTodosClientes)
                {
                    crear.Add(id);
                    ingresar.Add(id);
                }
            }
        }
        return new(consulta,crear,ingresar,global,memberships.Length>0);
    }
    public static string[] Gestores(ConfiguracionRepresentantes c,IReadOnlySet<int> representatives)=>
        c.Gestores.Where(x=>x.Activo&&representatives.Contains(x.RepresentanteId)).Select(x=>x.CodigoGestor.Trim())
            .Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
}
