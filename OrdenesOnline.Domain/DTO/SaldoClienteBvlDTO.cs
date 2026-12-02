namespace OrdenesOnline.Domain.DTO;

public sealed record SaldoClienteBvlDTO(string Moneda, decimal Saldo, DateOnly FechaCorte);

public sealed record SaldosClienteBvlDTO(decimal Soles, decimal Dolares, DateOnly FechaCorte);

public sealed record TenenciaClienteBvlDTO(string Instrumento, bool EsBono, decimal Cantidad, DateOnly FechaCorte);
