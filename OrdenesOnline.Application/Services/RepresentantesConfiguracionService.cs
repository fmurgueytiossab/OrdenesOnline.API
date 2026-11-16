using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class RepresentantesConfiguracionService(IRepresentantesConfiguracionRepository repository,
    IOpersabRepresentantesRepository opersab,IPropuestaRepository propuestas,IConfiguration settings,TimeProvider clock)
    : IPropuestaResponsablesService
{
    public bool Enabled=>bool.TryParse(settings["Representantes:UsarGestoresExplicitos"],out var enabled)&&enabled;
    public async Task<bool> IsAdminAsync(int actorId,CancellationToken ct)=>
        (await repository.ReadAsync(ct)).Usuarios.Any(x=>x.RepresentanteId==actorId&&x.Activo&&x.EsAdmin);
    private static void Require(bool valid,string message,int status=400)
    { if(!valid)throw new RepresentantesBusinessException(message,status); }
    public async Task<ConfiguracionRepresentantes> AdminReadAsync(int actorId,CancellationToken ct)
    {
        var c=await repository.ReadAsync(ct);Require(c.Usuarios.Any(x=>x.RepresentanteId==actorId&&x.Activo&&x.EsAdmin),"No tiene permiso de administracion.",403);return c;
    }
    public async Task<IReadOnlyList<GestorCatalogoDTO>> CatalogAsync(int actorId,CancellationToken ct)
    { await AdminReadAsync(actorId,ct);return await opersab.GestoresAsync(ct); }
    public async Task<IReadOnlyList<RepresentanteConfiguracionAuditoria>> AuditAsync(int actorId,CancellationToken ct)
    { await AdminReadAsync(actorId,ct);return await repository.AuditAsync(ct); }
    public async Task<IReadOnlyList<DisponibilidadRepresentanteDTO>> AvailabilityAsync(int actorId,CancellationToken ct)
    {
        var c=await AdminReadAsync(actorId,ct);var now=clock.GetUtcNow().UtcDateTime;
        return c.Usuarios.Select(x=>new DisponibilidadRepresentanteDTO(x.RepresentanteId,x.Nombre,x.Activo,
            x.Activo&&!c.Ausencias.Any(a=>a.RepresentanteId==x.RepresentanteId&&!a.Cancelada&&a.DesdeUtc<=now&&now<a.HastaUtc))).ToArray();
    }
    public async Task<ConfiguracionRepresentantes> ChangeAsync(int actorId,CambioRepresentante change,CancellationToken ct)=>
        await repository.TransactionAsync(true,async token=>
        {
            var c=await AdminReadAsync(actorId,token);
            Require(c.Revision==change.Revision,"La configuracion cambio. Actualice antes de guardar.",409);
            await ValidateAsync(c,actorId,change,token);
            await repository.SaveAsync(actorId,change,token);
            return await repository.ReadAsync(token);
        },ct);
    private async Task ValidateAsync(ConfiguracionRepresentantes c,int actor,CambioRepresentante v,CancellationToken ct)
    {
        bool User(int id)=>c.Usuarios.Any(x=>x.RepresentanteId==id);
        bool ActiveUser(int id)=>c.Usuarios.Any(x=>x.RepresentanteId==id&&x.Activo);
        if(v.Tipo is not "grupo")Require(User(v.RepresentanteId),"Representante inexistente.");
        switch(v.Tipo)
        {
            case "gestor":
                Require(v.CodigoGestor.Length is >0 and <=6&&v.CodigoGestor==v.CodigoGestor.Trim(),"Codigo de gestor invalido.");
                Require(!v.Activo||(await opersab.GestoresAsync(ct)).Any(x=>x.Codigo==v.CodigoGestor),"El gestor no existe o esta inactivo en OPERSAB.");break;
            case "grupo":
                Require(!string.IsNullOrWhiteSpace(v.Nombre)&&v.Nombre.Length<=100,"Nombre de grupo invalido.");
                Require(v.Id==0||c.Grupos.Any(x=>x.GrupoId==v.Id),"Grupo inexistente.");
                Require(!c.Grupos.Any(x=>x.GrupoId!=v.Id&&string.Equals(x.Nombre.Trim(),v.Nombre.Trim(),StringComparison.OrdinalIgnoreCase)),
                    "Ya existe un grupo con ese nombre.",409);
                var next=v.GrupoPadreId;HashSet<int> seen=[];var levels=0;
                while(next.HasValue)
                {
                    Require(next!=v.Id&&seen.Add(next.Value)&&++levels<=100,"La jerarquia contiene un ciclo o excede cien niveles.");
                    var parent=c.Grupos.SingleOrDefault(x=>x.GrupoId==next);Require(parent is not null,"Grupo padre inexistente.");next=parent!.GrupoPadreId;
                }break;
            case "miembro":Require(c.Grupos.Any(x=>x.GrupoId==v.Id),"Grupo inexistente.");break;
            case "perfil":Require(v.TipoRenta is "RV" or "RF","Renta invalida.");break;
            case "regla":
                Require(v.TipoRenta is "RV" or "RF","Renta invalida.");
                Require(v.Accion is "ENVIO_ORDEN" or "ENVIO_OPERACION","Accion invalida.");
                Require(v.ModoResolucion is "TITULAR" or "LISTA","Modo de resolucion invalido.");
                Require(v.Opciones.Length==v.Opciones.Distinct().Count(),"Hay responsables duplicados.");
                Require(v.ModoResolucion=="LISTA"?v.Opciones.Length>0:v.Opciones.Length==0,"TITULAR no admite alternativas; LISTA requiere al menos una.");
                Require(v.Opciones.All(ActiveUser),"Una alternativa no existe o esta inactiva.");break;
            case "ausencia":
                if(v.Id!=0){Require(c.Ausencias.Any(x=>x.AusenciaId==v.Id&&x.RepresentanteId==v.RepresentanteId&&!x.Cancelada),"Ausencia inexistente o cancelada.");break;}
                Require(v.Desde.HasValue&&v.Hasta.HasValue&&v.Hasta>v.Desde,"Indique un intervalo valido con zona horaria.");
                v.Detalle=RepresentanteAusenciasService.ValidateDetail(c,v.MotivoAusenciaId,v.Detalle);
                Require(!c.Ausencias.Any(x=>x.RepresentanteId==v.RepresentanteId&&!x.Cancelada&&x.DesdeUtc<v.Hasta!.Value.UtcDateTime&&x.HastaUtc>v.Desde!.Value.UtcDateTime),"La ausencia se superpone con otra vigente.",409);break;
            case "usuario":Require(v.Activo||v.RepresentanteId!=actor,"No puede desactivar su propia cuenta administradora.");break;
            default:throw new RepresentantesBusinessException("Tipo de cambio no permitido.",400);
        }
    }
    public async Task<ResponsablesPropuestaDTO> GetAsync(int actorId,string cosabcli,string instrumento,CancellationToken ct)
    {
        Require(Enabled,"El nuevo alcance aun no esta activado.",409);
        var c=await repository.ReadAsync(ct);
        var access=CarteraPolicy.Resolve(c,actorId);
        Require(access.Consulta.Count>0,"El usuario no existe o esta inactivo.",401);
        var gestor=await opersab.GestorClienteAsync(cosabcli.Trim(),ct);
        var titularIds=c.Gestores.Where(x=>x.Activo&&x.CodigoGestor==gestor&&access.Consulta.Contains(x.RepresentanteId)).Select(x=>x.RepresentanteId).Distinct().Order().ToArray();
        Require(gestor is not null&&titularIds.Length>0,
            access.ConsultaGlobalClientes?"El cliente es visible por consulta global, pero no tiene un titular de cartera configurado para propuestas.":"El cliente no pertenece a una cartera autorizada.",
            access.ConsultaGlobalClientes?409:403);
        var instrument=await opersab.InstrumentoAsync(instrumento,ct);
        var now=clock.GetUtcNow().UtcDateTime;
        string? UnavailableReason(UsuarioRepresentanteInfo user)
        {
            if(!user.Activo)return "Cuenta inactiva";
            if(string.IsNullOrWhiteSpace(user.Nombre)||!Corporate(user.CorreoCorporativo))return "Nombre o correo corporativo inválido";
            var reasons=c.Ausencias.Where(x=>x.RepresentanteId==user.RepresentanteId&&!x.Cancelada&&x.DesdeUtc<=now&&now<x.HastaUtc)
                .Select(x=>c.Motivos.SingleOrDefault(m=>m.MotivoAusenciaId==x.MotivoAusenciaId)?.Nombre??"Ausencia vigente")
                .Distinct().Order().ToArray();
            return reasons.Length==0?null:string.Join(" / ",reasons);
        }
        var result=new List<TitularResponsablesDTO>();
        foreach(var id in titularIds)
        {
            var titular=c.Usuarios.Single(x=>x.RepresentanteId==id);
            ReglaResponsable? Rule(string action)=>c.Reglas.SingleOrDefault(x=>x.Activo&&x.TitularRepresentanteId==id&&x.TipoRenta==instrument.Renta&&x.Accion==action);
            var order=Rule("ENVIO_ORDEN");var execution=Rule("ENVIO_OPERACION");
            List<ResponsableOpcionDTO> Options(ReglaResponsable? r)
            {
                if(r is null)return [];
                var ids=r.ModoResolucion=="TITULAR"?[id]:c.Opciones.Where(x=>x.ReglaId==r.ReglaId).Select(x=>x.ResponsableRepresentanteId).ToArray();
                return c.Usuarios.Where(x=>ids.Contains(x.RepresentanteId)).OrderBy(x=>x.RepresentanteId).Select(x=>
                {
                    var reason=UnavailableReason(x);
                    return new ResponsableOpcionDTO(x.RepresentanteId,x.Nombre,x.CorreoCorporativo,reason is null,reason);
                }).ToList();
            }
            var orders=Options(order);var operations=Options(execution);
            string Unavailable(string role,IReadOnlyList<ResponsableOpcionDTO> people)=>people.Count==1
                ? $"{people[0].Nombre} no está disponible: {people[0].MotivoNoDisponible}. No se puede enviar la orden."
                : $"No hay {role} disponibles. Revise sus estados de disponibilidad.";
            var error=!access.TieneGrupoActivo?CarteraPolicy.GrupoRequerido:
                order is null||execution is null?"Falta configurar una regla de orden o ejecucion para esta renta.":
                !orders.Any(x=>x.Disponible)?Unavailable("responsables de orden",orders):
                !operations.Any(x=>x.Disponible)?Unavailable("ejecutores",operations):null;
            result.Add(new(id,titular.Nombre,access.Crear.Contains(id),order?.ReglaId,execution?.ReglaId,orders,operations,error));
        }
        var revision=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(c.Revision+JsonSerializer.Serialize(new {actorId,cosabcli,instrumento,gestor,instrument.Renta,result}))));
        return new(instrument.Renta!,revision,result);
    }
    private static bool Corporate(string email)=>MailAddress.TryCreate(email,out var parsed)&&parsed.Address==email&&parsed.Host.Equals("seminariosab.com.pe",StringComparison.OrdinalIgnoreCase);
    public async Task SaveAsync(int actorId,Propuesta p,SeleccionResponsables v,CancellationToken ct)
    {
        await opersab.ReadConsistentAsync(sourceToken=>repository.TransactionAsync(false,async token=>
        {
            var options=await GetAsync(actorId,p.Cosabcli,p.Instrumento,token);
            Require(!string.IsNullOrEmpty(v.RevisionResponsables)&&v.RevisionResponsables==options.Revision,"Los responsables, permisos o disponibilidad cambiaron. Actualice la seleccion.",409);
            var t=v.TitularRepresentanteId.HasValue?options.Titulares.SingleOrDefault(x=>x.RepresentanteId==v.TitularRepresentanteId):options.Titulares.Count==1?options.Titulares[0]:null;
            Require(t is not null,"Seleccione un titular de cartera autorizado.",403);
            Require(t!.PuedeCrear,"Solo tiene permiso de consulta sobre esta cartera.",403);
            Require(t.Error is null,t.Error??"Reglas incompletas.",409);
            ResponsableOpcionDTO Select(IReadOnlyList<ResponsableOpcionDTO> list,int? selected)
            {
                var available=list.Where(x=>x.Disponible).ToArray();
                var person=selected.HasValue?available.SingleOrDefault(x=>x.RepresentanteId==selected):available.Length==1?available[0]:null;
                Require(person is not null,"Seleccione un responsable permitido y disponible.",403);return person!;
            }
            var order=Select(t.Orden,v.ResponsableOrdenRepresentanteId);var operation=Select(t.Operacion,v.ResponsableOperacionRepresentanteId);
            Require(v.ModalidadReferencia is "Inmediata" or "Manual","Seleccione Inmediata o Manual.");
            p.CreadoPorRepresentanteId=actorId;p.TitularRepresentanteId=t.RepresentanteId;p.ResponsableOrdenRepresentanteId=order.RepresentanteId;
            p.ResponsableOperacionRepresentanteId=operation.RepresentanteId;p.NombreOperador=order.Nombre;p.CorreoCorporativo=order.CorreoCorporativo;
            p.TipoRenta=options.TipoRenta;p.ModalidadReferencia=v.ModalidadReferencia;p.ReglaOrdenId=t.ReglaOrdenId;p.ReglaOperacionId=t.ReglaOperacionId;
            await propuestas.AddAsync(p,token);return true;
        },sourceToken),ct);
    }
}
