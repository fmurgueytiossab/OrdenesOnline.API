namespace OrdenesOnline.Domain.entities;

public static class PropuestaTrackingDay
{
    // Fecha_Registro is stored in UTC. Peru uses UTC-05 throughout the year.
    public static readonly TimeSpan PeruOffset = TimeSpan.FromHours(-5);

    public static (DateTime StartUtc, DateTime EndUtc) GetUtcRange(DateTimeOffset now)
    {
        var localDate = DateOnly.FromDateTime(now.ToOffset(PeruOffset).DateTime);
        return GetUtcRange(localDate, localDate);
    }

    public static (DateTime StartUtc, DateTime EndUtc) GetUtcRange(DateOnly desde, DateOnly hasta) =>
        (InicioDelDiaUtc(desde), InicioDelDiaUtc(hasta.AddDays(1)));

    private static DateTime InicioDelDiaUtc(DateOnly fecha) =>
        new DateTimeOffset(fecha.ToDateTime(TimeOnly.MinValue), PeruOffset).UtcDateTime;

    public static DateTime ToPeru(DateTime registeredUtc) =>
        DateTime.SpecifyKind(registeredUtc, DateTimeKind.Utc).Add(PeruOffset);
}
