namespace OrdenesOnline.Domain.entities;

public sealed record PropuestaSeguimientoSnapshot(
    bool RepresentanteExiste,
    IReadOnlyList<Propuesta> Propuestas,
    IReadOnlyDictionary<int, PropuestaFirmaSeguimiento>? Firmas = null,
    IReadOnlyList<string>? CosabcliIngresar = null,
    IReadOnlyDictionary<int,string>? NombresEjecutores = null,
    IReadOnlyDictionary<int,string>? NombresIngresadores = null);

public static class PropuestaIngresoPolicy
{
    public static bool Lista(Propuesta propuesta,PropuestaFirmaSeguimiento? firma) =>
        propuesta.Estado==PropuestaEstados.Aceptado && firma?.Completa==true;

    // Restriccion de etapa sobre propuestas ya autorizadas por creador, asignacion o cartera.
    public static bool CumpleEtapaDeIngreso(int actorId,Propuesta propuesta,PropuestaFirmaSeguimiento? firma) =>
        propuesta.CreadoPorRepresentanteId==actorId || propuesta.ResponsableOperacionRepresentanteId!=actorId
        || Lista(propuesta,firma) || propuesta.Estado==PropuestaEstados.Ingresado;
}

public sealed class PropuestaFirmaSeguimiento
{
    public int PropuestaId { get; set; }
    public string EstadoSobre { get; set; } = string.Empty;
    public int FirmasRequeridas { get; set; }
    public int FirmasCompletadas { get; set; }
    public int TotalFirmantes { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool Completa => EstadoSobre == "completed" && FirmasRequeridas is 1 or 2 or 3
        && FirmasCompletadas == FirmasRequeridas && TotalFirmantes == FirmasRequeridas;
}

public enum MarcarPropuestaIngresadaStatus { Success, RepresentanteNotFound, NotFound, NotSigned }
