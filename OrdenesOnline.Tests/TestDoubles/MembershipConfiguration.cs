using OrdenesOnline.Domain.DTO;

namespace OrdenesOnline.Tests.TestDoubles;

internal static class MembershipConfiguration
{
    public static ConfiguracionRepresentantes Create() => new() {
        Usuarios=Enumerable.Range(1,7).Select(id=>new UsuarioRepresentanteInfo(id,$"Persona {id}",$"persona{id}@seminariosab.com.pe",$"{id:00000000}",null,true,false,false)).ToList(),
        Grupos=[new(){GrupoId=1,Nombre="Grupo de prueba",Activo=true}],
        Miembros=Enumerable.Range(1,7).Select(id=>new OrdenesOnline.Domain.entities.GrupoRepresentanteMiembro{GrupoId=1,RepresentanteId=id,Activo=true}).ToList()
    };
}
