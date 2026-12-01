namespace OrdenesOnline.Domain.DTO;

public sealed record PropuestaSeguimientoItem(
    int CodigoOrden,
    string Cosabcli,
    DateOnly FechaPropuesta,
    TimeOnly? HoraPropuesta,
    string NumeroOperacion,
    string Instrumento,
    string Tipo,
    decimal CantidadPropuesta,
    decimal CantidadEjecutada,
    decimal CantidadAnulada,
    decimal CantidadPendiente,
    decimal? Precio,
    string Estado,
    string Mercado,
    bool PuedeMarcarIngresado = false,
    int? CreadoPorRepresentanteId = null, int? TitularRepresentanteId = null,
    int? ResponsableOrdenRepresentanteId = null, int? ResponsableOperacionRepresentanteId = null,
    string? NombreResponsableOrden = null, string? NombreResponsableOperacion = null,
    string? ModalidadReferencia = null, string? TipoRenta = null,
    int? IngresadoPorRepresentanteId = null,string? NombreIngresadoPor = null,DateTime? FechaIngresoUtc = null,
    bool PuedeCancelar = false,
    string? NombreCreador = null,
    string? NombreCanceladoPor = null,
    decimal? Monto = null,
    string? Moneda = null);

public sealed record PropuestaSeguimientoPage(
    IReadOnlyList<PropuestaSeguimientoItem> Items,
    int Page,
    int PageSize,
    int TotalCount,
    DateTimeOffset LastUpdatedAt);
