namespace OrdenesOnline.Domain.entities;

public static class PresupuestoCompra
{
    public static bool Aplica(string tipo, int cantidad) =>
        cantidad == 0 && (tipo.Trim().Equals("Compra", StringComparison.OrdinalIgnoreCase)
            || tipo.Trim().Equals("C", StringComparison.OrdinalIgnoreCase));

    public static bool MontoValido(decimal? monto) =>
        monto is > 0 and <= 9999999999999999.99m && decimal.Round(monto.Value, 2) == monto;
}
