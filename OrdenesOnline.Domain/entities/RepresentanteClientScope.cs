namespace OrdenesOnline.Domain.entities;

public sealed record RepresentanteClientScope(
    bool RepresentanteExiste,
    IReadOnlyList<string> Gestores,
    IReadOnlyList<string> Cosabcli,
    IReadOnlyList<string>? CosabcliCrear = null,
    IReadOnlyList<string>? CosabcliIngresar = null,
    bool ConsultaGlobalClientes = false)
{
    public bool PuedeCrear(string codigo)=>(CosabcliCrear??Cosabcli).Contains(codigo.Trim(),StringComparer.OrdinalIgnoreCase);
    public bool PuedeIngresar(string codigo)=>(CosabcliIngresar??Cosabcli).Contains(codigo.Trim(),StringComparer.OrdinalIgnoreCase);
}
