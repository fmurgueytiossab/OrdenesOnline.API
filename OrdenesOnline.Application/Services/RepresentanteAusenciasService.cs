using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Application.Services;

public sealed class RepresentanteAusenciasService(IRepresentantesConfiguracionRepository repository,TimeProvider clock)
{
    // Calendario de Lima; hoy comienza al registrar y los días futuros a medianoche.
    // El fin permanece exclusivo, al empezar el día posterior al último elegido. Todo se guarda en UTC.
    private static readonly TimeSpan LimaOffset=TimeSpan.FromHours(-5);
    private DateOnly Today=>DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(LimaOffset).DateTime);
    private static void Require(bool valid,string message,int status=400)
    { if(!valid)throw new RepresentantesBusinessException(message,status); }
    private static UsuarioRepresentanteInfo Actor(ConfiguracionRepresentantes c,int actorId)
    {
        var actor=c.Usuarios.SingleOrDefault(x=>x.RepresentanteId==actorId&&x.Activo);
        Require(actor is not null,"La cuenta no existe o esta inactiva.",401);return actor!;
    }
    private static DateTime Start(DateOnly date)=>new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue),LimaOffset).UtcDateTime;
    private static DateTimeOffset Utc(DateTime date)=>new(DateTime.SpecifyKind(date,DateTimeKind.Utc));
    private static string State(RepresentanteAusencia row,DateTime now)=>row.Cancelada?"CANCELADA":
        row.HastaUtc<=now?"FINALIZADA":row.DesdeUtc>now?"PROGRAMADA":"VIGENTE";
    private RepresentanteAusenciasDTO Response(ConfiguracionRepresentantes c,int actorId,bool admin,
        int? representanteId=null,DateOnly? desde=null,DateOnly? hasta=null,string? estado=null)
    {
        var actor=Actor(c,actorId);var now=clock.GetUtcNow().UtcDateTime;
        var users=c.Usuarios.ToDictionary(x=>x.RepresentanteId);var reasons=c.Motivos.ToDictionary(x=>x.MotivoAusenciaId);
        var rows=c.Ausencias.Where(x=>admin||x.RepresentanteId==actorId);
        if(representanteId.HasValue)rows=rows.Where(x=>x.RepresentanteId==representanteId);
        if(desde.HasValue)rows=rows.Where(x=>x.HastaUtc>Start(desde.Value));
        if(hasta.HasValue){var end=Start(hasta.Value.AddDays(1));rows=rows.Where(x=>x.DesdeUtc<end);}
        if(estado is not null)rows=rows.Where(x=>State(x,now)==estado);
        return new(c.Revision,Today,actorId,actor.Nombre,
            !c.Ausencias.Any(x=>x.RepresentanteId==actorId&&!x.Cancelada&&x.DesdeUtc<=now&&now<x.HastaUtc),
            c.Motivos.Where(x=>x.Activo).OrderBy(x=>x.Nombre).Select(x=>new MotivoAusenciaDTO(x.MotivoAusenciaId,x.Nombre,x.Codigo)).ToArray(),
            (admin?c.Usuarios:[actor]).OrderBy(x=>x.Nombre).Select(x=>new RepresentanteAusenciaPersonaDTO(x.RepresentanteId,x.Nombre)).ToArray(),
            rows.OrderByDescending(x=>x.DesdeUtc).ThenByDescending(x=>x.AusenciaId).Select(x=>new RepresentanteAusenciaRegistroDTO(
                x.AusenciaId,x.RepresentanteId,users[x.RepresentanteId].Nombre,reasons[x.MotivoAusenciaId].Nombre,
                Utc(x.DesdeUtc),Utc(x.HastaUtc),State(x,now),x.RepresentanteId==actorId&&!x.Cancelada&&now<x.HastaUtc,
                x.ModificadoPorId,Utc(x.FechaModificacionUtc),x.Detalle)).ToArray());
    }
    public async Task<RepresentanteAusenciasDTO> MineAsync(int actorId,CancellationToken ct)=>
        Response(await repository.ReadAsync(ct),actorId,false);
    public async Task<RepresentanteAusenciasDTO> RegisterAsync(int actorId,int? representanteId,DateOnly? desde,DateOnly? hasta,string? estado,CancellationToken ct)
    {
        var c=await repository.ReadAsync(ct);var actor=Actor(c,actorId);
        Require(actor.EsAdmin,"No tiene permiso para consultar el registro de ausencias.",403);
        Require(!desde.HasValue||!hasta.HasValue||desde<=hasta,"El rango de consulta no es valido.");
        Require(hasta!=DateOnly.MaxValue,"La fecha final no es valida.");
        Require(estado is null or "VIGENTE" or "PROGRAMADA" or "FINALIZADA" or "CANCELADA","Estado de ausencia invalido.");
        Require(!representanteId.HasValue||c.Usuarios.Any(x=>x.RepresentanteId==representanteId),"Representante inexistente.",404);
        return Response(c,actorId,true,representanteId,desde,hasta,estado);
    }
    public Task<RepresentanteAusenciasDTO> CreateMineAsync(int actorId,RegistrarMiAusenciaRequest request,CancellationToken ct)=>
        repository.TransactionAsync(true,async token=>
        {
            var c=await repository.ReadAsync(token);Actor(c,actorId);
            Require(c.Revision==request.Revision,"La disponibilidad cambio. Actualice antes de guardar.",409);
            Require(request.Periodo is "HOY" or "FECHAS","Seleccione hoy o un rango de fechas.");
            Require(request.Periodo!="HOY"||(!request.Desde.HasValue&&!request.Hasta.HasValue),"Para hoy no envie fechas adicionales.");
            var receivedAt=clock.GetUtcNow();
            var today=DateOnly.FromDateTime(receivedAt.ToOffset(LimaOffset).DateTime);
            var first=request.Periodo=="HOY"?today:request.Desde;var last=request.Periodo=="HOY"?today:request.Hasta;
            Require(first.HasValue&&last.HasValue&&first>=today&&last>=first&&last<DateOnly.MaxValue,
                "Indique fechas validas, desde hoy, con fecha final igual o posterior a la inicial.");
            var detail=ValidateDetail(c,request.MotivoAusenciaId,request.Detalle);
            // datetime2(3): truncar a milisegundos evita redondear el último instante del día al siguiente.
            var receivedUtc=receivedAt.UtcDateTime;
            var start=first==today?new DateTime(receivedUtc.Ticks-receivedUtc.Ticks%TimeSpan.TicksPerMillisecond,DateTimeKind.Utc):Start(first!.Value);
            var end=Start(last!.Value.AddDays(1));
            Require(!c.Ausencias.Any(x=>x.RepresentanteId==actorId&&!x.Cancelada&&x.DesdeUtc<end&&start<x.HastaUtc),
                "Ya existe una ausencia que coincide con esas fechas.",409);
            await repository.SaveAsync(actorId,new(){Tipo="ausencia",RepresentanteId=actorId,MotivoAusenciaId=request.MotivoAusenciaId,
                Desde=Utc(start),Hasta=Utc(end),Detalle=detail},token);
            return Response(await repository.ReadAsync(token),actorId,false);
        },ct);
    public Task<RepresentanteAusenciasDTO> CancelMineAsync(int actorId,int ausenciaId,CancelarMiAusenciaRequest request,CancellationToken ct)=>
        repository.TransactionAsync(true,async token=>
        {
            var c=await repository.ReadAsync(token);Actor(c,actorId);
            Require(c.Revision==request.Revision,"La disponibilidad cambio. Actualice antes de guardar.",409);
            var row=c.Ausencias.SingleOrDefault(x=>x.AusenciaId==ausenciaId&&x.RepresentanteId==actorId);
            Require(row is not null,"Ausencia propia no encontrada.",404);
            Require(!row!.Cancelada&&row.HastaUtc>clock.GetUtcNow().UtcDateTime,"Solo puede cancelar ausencias vigentes o futuras.",409);
            await repository.SaveAsync(actorId,new(){Tipo="ausencia",Id=ausenciaId,RepresentanteId=actorId},token);
            return Response(await repository.ReadAsync(token),actorId,false);
        },ct);
    internal static string? ValidateDetail(ConfiguracionRepresentantes c,int motivoId,string? value)
    {
        var reason=c.Motivos.SingleOrDefault(x=>x.Activo&&x.MotivoAusenciaId==motivoId);
        Require(reason is not null,"Seleccione un motivo de ausencia activo.");
        var detail=value?.Trim();
        Require(detail is null||detail.Length<=500,"El detalle admite hasta 500 caracteres.");
        if(reason!.Codigo=="OTRO")Require(!string.IsNullOrWhiteSpace(detail),"Indique el motivo de su ausencia al elegir Otro.");
        else Require(string.IsNullOrWhiteSpace(detail),"El detalle corresponde al motivo Otro.");
        return string.IsNullOrWhiteSpace(detail)?null:detail;
    }
}
