using System.Globalization;
using OrdenesOnline.Domain.DTO;
using PhoneNumbers;

namespace OrdenesOnline.Domain.entities;

public static class TelefonoContacto
{
    private const int CapacidadNucel = 15;
    private static readonly PhoneNumberUtil PhoneUtil = PhoneNumberUtil.GetInstance();
    private static readonly HashSet<string> Paises = PhoneUtil.GetSupportedRegions();

    public static IReadOnlyList<PaisTelefonoDTO> Catalogo { get; } = Paises.Order(StringComparer.Ordinal)
        .Select(pais => new PaisTelefonoDTO(pais, $"+{PhoneUtil.GetCountryCodeForRegion(pais)}")).ToArray();

    public static string Normalizar(EditarCelularRequest cambio)
    {
        var numero = cambio.Numero?.Trim() ?? throw new RepresentantesBusinessException("Indique el número de celular.", 400);
        if (numero.Length == 0) return "";

        var pais = cambio.Pais?.Trim().ToUpperInvariant();
        if (pais is null || !Paises.Contains(pais))
            throw new RepresentantesBusinessException("Seleccione el país o territorio del celular.", 400);

        var entrada = ConPrefijoInternacional(Limpiar(numero));
        var phone = Parse(pais == "PE" ? SinPrefijoPeruLegado(entrada) : entrada, pais);
        if (phone is null || !PhoneUtil.IsValidNumberForRegion(phone, pais) || !EsCelular(phone))
            throw new RepresentantesBusinessException("Ingrese un celular válido para el país o territorio seleccionado.", 400);

        var internacional = PhoneUtil.Format(phone, PhoneNumberFormat.E164);
        if (internacional.Length > CapacidadNucel)
            throw new RepresentantesBusinessException("El celular con prefijo supera los 15 caracteres que admite OPERSAB.", 400);

        return internacional;
    }

    public static (string? Pais, string Numero, string? Internacional, bool Historico) ParaEdicion(string numero)
    {
        var entrada = SinPrefijoPeruLegado(ConPrefijoInternacional(Limpiar(numero)));
        var prefijoExplicito = entrada.StartsWith('+');
        var digitos = prefijoExplicito ? entrada[1..] : entrada;
        if (digitos.Length == 0 || (!prefijoExplicito && digitos.Length < 10) || !digitos.All(char.IsAsciiDigit))
            return (null, numero, null, false);

        // MTC, abril de 2008: anteponer 9 a los antiguos móviles de ocho dígitos de Lima y Callao.
        var historico = digitos.Length == 11 && digitos.StartsWith("5119", StringComparison.Ordinal);
        var candidato = historico ? "+519" + digitos[3..] : "+" + digitos;
        var phone = Parse(candidato, null);
        if (phone is null || !EsCelular(phone)) return (null, numero, null, false);

        var pais = PhoneUtil.GetRegionCodeForNumber(phone);
        var internacional = PhoneUtil.Format(phone, PhoneNumberFormat.E164);
        // La inferencia de un prefijo sin signo + no debe recortar dígitos adicionales.
        if (pais is null || !Paises.Contains(pais) || internacional.Length > CapacidadNucel ||
            (!prefijoExplicito && internacional != candidato))
            return (null, numero, null, false);

        return (pais, PhoneUtil.GetNationalSignificantNumber(phone), internacional, historico);
    }

    public static string? ParaFirma(string? numero)
    {
        var entrada = ConPrefijoInternacional(Limpiar(numero ?? ""));
        // Para teléfonos sin prefijo internacional explícito, se conservan solo las variantes peruanas ya admitidas.
        entrada = entrada switch
        {
            { Length: 9 } when entrada.StartsWith('9') => "+51" + entrada,
            { Length: 11 } when entrada.StartsWith("519", StringComparison.Ordinal) => "+" + entrada,
            { Length: 12 } when entrada.StartsWith("0519", StringComparison.Ordinal) => "+" + entrada[1..],
            { Length: 13 } when entrada.StartsWith("+0519", StringComparison.Ordinal) => "+" + entrada[2..],
            _ => entrada
        };
        return ParseCelularInternacional(entrada) is null ? null : entrada;
    }

    public static (string CodigoPais, string NumeroNacional) SepararParaFirma(string internacional)
    {
        var phone = ParseCelularInternacional(internacional)
            ?? throw new InvalidOperationException("El celular del firmante debe estar en formato internacional válido.");
        return (phone.CountryCode.ToString(CultureInfo.InvariantCulture), PhoneUtil.GetNationalSignificantNumber(phone));
    }

    private static PhoneNumber? ParseCelularInternacional(string numero)
    {
        if (numero.Length > 16 || !numero.StartsWith('+')) return null;
        var phone = Parse(numero, null);
        return phone is not null && EsCelular(phone) && numero == PhoneUtil.Format(phone, PhoneNumberFormat.E164)
            ? phone : null;
    }

    private static bool EsCelular(PhoneNumber phone) =>
        PhoneUtil.GetNumberType(phone) is PhoneNumberType.MOBILE or PhoneNumberType.FIXED_LINE_OR_MOBILE;

    private static string Limpiar(string numero) =>
        string.Concat(numero.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '.' or '(' or ')')));

    private static string ConPrefijoInternacional(string entrada) => entrada switch
    {
        _ when entrada.StartsWith("+00", StringComparison.Ordinal) => "+" + entrada[3..],
        _ when entrada.StartsWith("00", StringComparison.Ordinal) => "+" + entrada[2..],
        _ => entrada
    };

    private static string SinPrefijoPeruLegado(string entrada)
    {
        var digitos = entrada.StartsWith('+') ? entrada[1..] : entrada;
        if (entrada.Length == 12 && entrada.StartsWith("0519", StringComparison.Ordinal))
            return "+" + entrada[1..];
        // En 2010 se retiró el código de ciudad para llamadas a móviles (Área Virtual Móvil).
        if (digitos.Length == 12 && digitos.StartsWith("5119", StringComparison.Ordinal))
            return "+51" + digitos[3..];
        return entrada;
    }

    private static PhoneNumber? Parse(string numero, string? pais)
    {
        var digitos = numero.StartsWith('+') ? numero[1..] : numero;
        if (digitos.Length == 0 || !digitos.All(char.IsAsciiDigit)) return null;

        try { return PhoneUtil.Parse(numero, pais); }
        catch (NumberParseException) { return null; }
    }
}
