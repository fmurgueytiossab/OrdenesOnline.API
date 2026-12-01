using Microsoft.Extensions.Configuration;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Domain.entities;
using OrdenesOnline.Domain.interfaces;

namespace OrdenesOnline.Tests;

public sealed class RepresentantesConfiguracionTests
{
    [Theory]
    [InlineData("sin_membresia")]
    [InlineData("membresia_inactiva")]
    [InlineData("grupo_inactivo")]
    [InlineData("padre_inactivo")]
    public async Task ActiveGroupIsRequiredToCreateEvenOwnPortfolioAndAdministratorDoesNotBypassIt(string scenario)
    {
        var f=new Fixture();f.Config.Usuarios[2]=f.Config.Usuarios[2] with{EsAdmin=true};
        var member=f.Config.Miembros.Single(m=>m.RepresentanteId==3);
        if(scenario=="sin_membresia")f.Config.Miembros.Remove(member);
        if(scenario=="membresia_inactiva")member.Activo=false;
        if(scenario=="grupo_inactivo")f.Config.Grupos.Single(g=>g.GrupoId==30).Activo=false;
        if(scenario=="padre_inactivo")f.Config.Grupos.Single(g=>g.GrupoId==20).Activo=false;
        var access=CarteraPolicy.Resolve(f.Config,3);
        Assert.False(access.TieneGrupoActivo);Assert.Empty(access.Crear);Assert.Contains(3,access.Consulta);
        var choices=await f.Service.GetAsync(3,"000123","ACCION",default);
        var titular=Assert.Single(choices.Titulares);Assert.False(titular.PuedeCrear);Assert.Equal(CarteraPolicy.GrupoRequerido,titular.Error);
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(3,new(){Cosabcli="000123",Instrumento="ACCION"},new(3,2,5,"Manual",choices.Revision),default));
        Assert.Empty(f.Proposals.Saved);
    }
    private static UsuarioRepresentanteInfo User(int id)=>new(id,$"Persona {id}",$"persona{id}@seminariosab.com.pe","12345678",null,true,false,false);
    internal static ConfiguracionRepresentantes Configuration()=>new() {
        Revision=new('A',64),Usuarios=[User(1),User(2),User(3),User(4),User(5),User(6)],
        Grupos=[new(){GrupoId=10,Nombre="Direccion"},new(){GrupoId=20,Nombre="A",GrupoPadreId=10},new(){GrupoId=30,Nombre="A1",GrupoPadreId=20},new(){GrupoId=40,Nombre="B",GrupoPadreId=10}],
        Miembros=[new(){GrupoId=10,RepresentanteId=1,IncluyeDescendientes=true},new(){GrupoId=20,RepresentanteId=2,IncluyeDescendientes=true},
            new(){GrupoId=30,RepresentanteId=3},new(){GrupoId=30,RepresentanteId=4},new(){GrupoId=40,RepresentanteId=5}],
        Gestores=[new(){RepresentanteId=2,CodigoGestor="000002"},new(){RepresentanteId=3,CodigoGestor="000003"},
            new(){RepresentanteId=3,CodigoGestor="000004"},new(){RepresentanteId=4,CodigoGestor="000005"},new(){RepresentanteId=5,CodigoGestor="000006"}],
        Reglas=[new(){ReglaId=1,TitularRepresentanteId=3,TipoRenta="RV",Accion="ENVIO_ORDEN",ModoResolucion="LISTA"},
            new(){ReglaId=2,TitularRepresentanteId=3,TipoRenta="RV",Accion="ENVIO_OPERACION",ModoResolucion="LISTA"}],
        Opciones=[new(){ReglaId=1,ResponsableRepresentanteId=2},new(){ReglaId=2,ResponsableRepresentanteId=5},new(){ReglaId=2,ResponsableRepresentanteId=6}]
    };
    [Fact] public void HierarchySharesOwnPortfoliosWithoutUpwardOrLateralInheritance()
    {
        var c=Configuration();
        Assert.Equal(new[]{1,2,3,4,5},CarteraPolicy.Resolve(c,1).Consulta.Order());
        Assert.Equal(new[]{2,3,4},CarteraPolicy.Resolve(c,2).Consulta.Order());
        Assert.Equal(new[]{3,4},CarteraPolicy.Resolve(c,3).Consulta.Order());
        Assert.Equal(new[]{3,4},CarteraPolicy.Resolve(c,4).Consulta.Order());
        Assert.Equal(new[]{5},CarteraPolicy.Resolve(c,5).Consulta.Order());
        Assert.Equal(new[]{6},CarteraPolicy.Resolve(c,6).Consulta.Order());
        Assert.Equal(new[]{"000003","000004","000005"},CarteraPolicy.Gestores(c,CarteraPolicy.Resolve(c,3).Consulta));
        Assert.Equal(new[]{3,4},CarteraPolicy.Resolve(c,3).Crear.Order());
        Assert.Equal(new[]{3,4},CarteraPolicy.Resolve(c,3).Ingresar.Order());
    }
    [Fact] public void MultipleMembershipDoesNotPropagateAnotherMembersExternalAccess()
    {
        var c=Configuration();c.Miembros.Add(new(){GrupoId=40,RepresentanteId=4});
        Assert.DoesNotContain(5,CarteraPolicy.Resolve(c,3).Consulta);
        Assert.Contains(5,CarteraPolicy.Resolve(c,4).Consulta);
        Assert.DoesNotContain(5,CarteraPolicy.Resolve(c,3).Crear);
        Assert.Contains(5,CarteraPolicy.Resolve(c,4).Crear);
        c.Grupos.Single(x=>x.GrupoId==20).Activo=false;
        Assert.Equal(new[]{3},CarteraPolicy.Resolve(c,3).Consulta.Order());
    }
    [Fact] public void MasterConsultsAllWithoutGrantingOperationsOrGlobalAccessToPeers()
    {
        var c=Configuration();c.Grupos[0].PuedeConsultarTodosClientes=true;
        var master=CarteraPolicy.Resolve(c,1);
        Assert.True(master.ConsultaGlobalClientes);Assert.Equal(6,master.Consulta.Count);
        Assert.Equal(new[]{1},master.Crear);Assert.Equal(new[]{1},master.Ingresar);
        Assert.False(CarteraPolicy.Resolve(c,3).ConsultaGlobalClientes);
        c.Miembros.Add(new(){GrupoId=40,RepresentanteId=1});
        Assert.Equal(new[]{1,5},CarteraPolicy.Resolve(c,1).Crear.Order());
        Assert.Equal(new[]{1,5},CarteraPolicy.Resolve(c,1).Ingresar.Order());
        Assert.False(CarteraPolicy.Resolve(c,5).ConsultaGlobalClientes);
        c.Miembros[0].Activo=false;Assert.False(CarteraPolicy.Resolve(c,1).ConsultaGlobalClientes);
        c.Miembros[0].Activo=true;c.Usuarios[0]=c.Usuarios[0] with{Activo=false};
        Assert.False(CarteraPolicy.Resolve(c,1).ConsultaGlobalClientes);
    }
    [Fact] public async Task TitlesDoNotFilterTheFourExplicitRfExecutorsAndMasterCannotCreateForOthers()
    {
        var f=new Fixture();f.Config.Grupos[0].PuedeConsultarTodosClientes=true;
        foreach(var rule in f.Config.Reglas)rule.TipoRenta="RF";
        f.Config.Opciones.RemoveAll(x=>x.ReglaId==2);
        foreach(var id in new[]{2,4,5,6})
        {
            f.Config.Opciones.Add(new(){ReglaId=2,ResponsableRepresentanteId=id});
            f.Config.Perfiles.Add(new(){RepresentanteId=id,TipoRenta="RF",EsAsesor=false,EsOperador=false});
        }
        var options=await f.Service.GetAsync(1,"000123","BONO",default);
        var titular=Assert.Single(options.Titulares);
        Assert.Equal(new[]{2,4,5,6},titular.Operacion.Select(x=>x.RepresentanteId));
        Assert.False(titular.PuedeCrear);
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(1,new(){Cosabcli="000123",Instrumento="BONO"},new(3,2,4,"Manual",options.Revision),default));
        Assert.Empty(f.Proposals.Saved);
    }
    [Fact] public async Task DifferentCreatorOwnerOrderResponsibleAndExecutorPersistWithoutApproval()
    {
        var f=new Fixture();
        var options=await f.Service.GetAsync(4,"000123","ACCION",default);
        var p=new Propuesta{Cosabcli="000123",Instrumento="ACCION",Estado=PropuestaEstados.Pendiente};
        await f.Service.SaveAsync(4,p,new(3,2,5,"Manual",options.Revision),default);
        Assert.Same(p,Assert.Single(f.Proposals.Saved));Assert.Equal(4,p.CreadoPorRepresentanteId);
        Assert.Equal(3,p.TitularRepresentanteId);Assert.Equal(2,p.ResponsableOrdenRepresentanteId);Assert.Equal(5,p.ResponsableOperacionRepresentanteId);
        Assert.Equal("Persona 2",p.NombreOperador);Assert.Equal("persona2@seminariosab.com.pe",p.CorreoCorporativo);
        Assert.Equal("Manual",p.ModalidadReferencia);Assert.Equal(PropuestaEstados.Pendiente,p.Estado);
    }
    [Fact] public async Task MasterConsultationCannotCreateEvenWithForgedResponsibleIds()
    {
        var f=new Fixture();f.Config.Grupos[0].PuedeConsultarTodosClientes=true;var options=await f.Service.GetAsync(1,"000123","ACCION",default);
        var ex=await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(1,new(){Cosabcli="000123",Instrumento="ACCION"},new(3,2,5,"Inmediata",options.Revision),default));
        Assert.Equal(403,ex.StatusCode);Assert.Empty(f.Proposals.Saved);
    }
    [Fact]
    public async Task GlobalRepresentativeCreatesForUnassignedClientUsingTheirOwnRules()
    {
        var f = new Fixture();
        f.Config.Grupos.Single(g => g.GrupoId == 30).PuedeConsultarTodosClientes = true;
        f.Opersab.Cartera = new(null);

        var options = await f.Service.GetAsync(3, "000123", "ACCION", default);
        var titular = Assert.Single(options.Titulares);
        Assert.Equal(3, titular.RepresentanteId);
        Assert.True(titular.PuedeCrear);
        Assert.Null(titular.Error);
        Assert.Equal(2, Assert.Single(titular.Orden).RepresentanteId);

        var proposal = new Propuesta { Cosabcli = "000123", Instrumento = "ACCION" };
        var selection = new SeleccionResponsables(3, 2, 5, "Manual", options.Revision);
        f.Opersab.Cartera = new("000003");
        var stale = await Assert.ThrowsAsync<RepresentantesBusinessException>(
            () => f.Service.SaveAsync(3, proposal, selection, default));
        Assert.Equal(409, stale.StatusCode);
        Assert.Empty(f.Proposals.Saved);

        f.Opersab.Cartera = new(null);
        await f.Service.SaveAsync(3, proposal, selection, default);
        Assert.Same(proposal, Assert.Single(f.Proposals.Saved));
        Assert.Equal(3, proposal.CreadoPorRepresentanteId);
        Assert.Equal(3, proposal.TitularRepresentanteId);
        Assert.Equal(2, proposal.ResponsableOrdenRepresentanteId);
        Assert.Equal(5, proposal.ResponsableOperacionRepresentanteId);
    }

    [Theory]
    [InlineData(false, true, null, 403)]
    [InlineData(true, false, null, 403)]
    [InlineData(true, true, "999999", 409)]
    public async Task OnlyVisibleExistingClientsWithoutAGestorUseTheCreatorAsOwner(
        bool global, bool clientExists, string? gestor, int expectedStatus)
    {
        var f = new Fixture();
        f.Config.Grupos.Single(g => g.GrupoId == 30).PuedeConsultarTodosClientes = global;
        f.Opersab.Cartera = clientExists ? new(gestor) : null;

        var error = await Assert.ThrowsAsync<RepresentantesBusinessException>(
            () => f.Service.GetAsync(3, "000123", "ACCION", default));
        Assert.Equal(expectedStatus, error.StatusCode);
    }
    [Fact] public async Task AvailabilityIsRevalidatedBetweenOptionsAndConfirmation()
    {
        var f=new Fixture();var options=await f.Service.GetAsync(3,"000123","ACCION",default);
        f.Config.Ausencias.Add(new(){RepresentanteId=5,DesdeUtc=DateTime.UtcNow.AddDays(-1),HastaUtc=DateTime.UtcNow.AddDays(1)});
        var ex=await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(3,new(){Cosabcli="000123",Instrumento="ACCION"},new(3,2,5,"Manual",options.Revision),default));
        Assert.Equal(409,ex.StatusCode);Assert.Empty(f.Proposals.Saved);
        var refresh=await f.Service.GetAsync(3,"000123","ACCION",default);
        Assert.Equal(6,Assert.Single(refresh.Titulares[0].Operacion,x=>x.Disponible).RepresentanteId);
        Assert.False(refresh.Titulares[0].Operacion.Single(x=>x.RepresentanteId==5).Disponible);
        var unavailable=await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(3,new(){Cosabcli="000123",Instrumento="ACCION"},new(3,2,5,"Manual",refresh.Revision),default));
        Assert.Equal(403,unavailable.StatusCode);Assert.Empty(f.Proposals.Saved);
    }
    [Fact] public async Task OwnerOnMedicalLeaveIsVisibleInBothRolesButCannotBeSelectedUntilCancellation()
    {
        var f=new Fixture();foreach(var rule in f.Config.Reglas)rule.ModoResolucion="TITULAR";
        f.Config.Motivos.Add(new(){MotivoAusenciaId=1,Nombre="Descanso médico",Codigo="DESCANSO_MEDICO"});
        var absence=new RepresentanteAusencia{RepresentanteId=3,MotivoAusenciaId=1,DesdeUtc=DateTime.UtcNow.AddHours(-1),HastaUtc=DateTime.UtcNow.AddHours(1)};
        f.Config.Ausencias.Add(absence);
        var options=await f.Service.GetAsync(3,"000123","ACCION",default);var titular=Assert.Single(options.Titulares);
        Assert.Equal(3,titular.RepresentanteId);
        foreach(var person in new[]{Assert.Single(titular.Orden),Assert.Single(titular.Operacion)})
        {
            Assert.Equal(3,person.RepresentanteId);Assert.Equal("Persona 3",person.Nombre);Assert.False(person.Disponible);Assert.Equal("Descanso médico",person.MotivoNoDisponible);
        }
        Assert.Contains("Descanso médico",titular.Error);
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(3,new(){Cosabcli="000123",Instrumento="ACCION"},new(3,3,3,"Inmediata",options.Revision),default));
        Assert.Empty(f.Proposals.Saved);
        absence.Cancelada=true;
        var restored=await f.Service.GetAsync(3,"000123","ACCION",default);
        Assert.True(Assert.Single(restored.Titulares[0].Orden).Disponible);Assert.True(Assert.Single(restored.Titulares[0].Operacion).Disponible);
        Assert.Null(restored.Titulares[0].Error);Assert.NotEqual(options.Revision,restored.Revision);
    }
    [Fact] public async Task InactiveAndAbsentExecutorsRemainVisibleButUnavailableWithoutInventingFallbacks()
    {
        var f=new Fixture();f.Config.Usuarios[4]=f.Config.Usuarios[4] with{Activo=false};
        f.Config.Ausencias.Add(new(){RepresentanteId=6,DesdeUtc=DateTime.UtcNow.AddDays(-1),HastaUtc=DateTime.UtcNow.AddDays(1)});
        var options=await f.Service.GetAsync(3,"000123","ACCION",default);
        Assert.Equal(2,options.Titulares[0].Operacion.Count);
        Assert.All(options.Titulares[0].Operacion,x=>Assert.False(x.Disponible));Assert.NotNull(options.Titulares[0].Error);
    }
    [Fact] public async Task MultipleOptionsRequireExplicitChoiceAndUnknownClientIsDenied()
    {
        var f=new Fixture();var options=await f.Service.GetAsync(3,"000123","ACCION",default);
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.SaveAsync(3,new(){Cosabcli="000123",Instrumento="ACCION"},new(3,2,null,"Manual",options.Revision),default));
        await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>f.Service.GetAsync(5,"000123","ACCION",default));
        Assert.Empty(f.Proposals.Saved);
    }
    [Fact] public async Task EqualityMeansOwnerEvenWhenAnotherGroupMemberPrepares()
    {
        var f=new Fixture();f.Config.Reglas[0].ModoResolucion="TITULAR";
        
        var options=await f.Service.GetAsync(4,"000123","ACCION",default);
        Assert.Equal(3,Assert.Single(options.Titulares[0].Orden).RepresentanteId);
    }
    private sealed class Fixture
    {
        public ConfiguracionRepresentantes Config=Configuration();public ProposalFake Proposals=new();
        public OpersabFake Opersab { get; } = new();
        public RepresentantesConfiguracionService Service=>new(new ConfigFake(Config),Opersab,Proposals,
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Representantes:UsarGestoresExplicitos","true"}}).Build(),TimeProvider.System);
    }
    internal sealed class ConfigFake(ConfiguracionRepresentantes config):IRepresentantesConfiguracionRepository
    {
        public Task<ConfiguracionRepresentantes> ReadAsync(CancellationToken ct)=>Task.FromResult(config);
        public Task<T> TransactionAsync<T>(bool admin,Func<CancellationToken,Task<T>> action,CancellationToken ct)=>action(ct);
        public Task SaveAsync(int id,CambioRepresentante c,CancellationToken ct)=>throw new NotSupportedException();
        public Task<IReadOnlyList<RepresentanteConfiguracionAuditoria>> AuditAsync(CancellationToken ct)=>throw new NotSupportedException();
    }
    internal sealed class OpersabFake:IOpersabRepresentantesRepository
    {
        public CarteraClienteDTO? Cartera { get; set; } = new("000003");
        public IReadOnlyList<GestorCatalogoDTO> Gestores { get; init; } = [new("000003", "Gestor")];
        public Task<T> ReadConsistentAsync<T>(Func<CancellationToken,Task<T>> action,CancellationToken ct)=>action(ct);
        public Task<CarteraClienteDTO?> CarteraClienteAsync(string code,CancellationToken ct)=>Task.FromResult(Cartera);
        public Task<InstrumentoRentaDTO> InstrumentoAsync(string instrument,CancellationToken ct)=>Task.FromResult(new InstrumentoRentaDTO(instrument,instrument=="BONO"?"9":"1",instrument=="BONO"?"RF":"RV"));
        public Task<IReadOnlyList<GestorCatalogoDTO>> GestoresAsync(CancellationToken ct)=>Task.FromResult(Gestores);
    }
    internal sealed class ProposalFake:IPropuestaRepository
    {
        public List<Propuesta> Saved=[];
        public Task AddAsync(Propuesta p,CancellationToken ct=default){Saved.Add(p);return Task.CompletedTask;}
        public Task<IEnumerable<Propuesta>> GetAllAsync(CancellationToken ct=default)=>Task.FromResult<IEnumerable<Propuesta>>(Saved);
        public Task<Propuesta?> GetByIdAsync(int id,CancellationToken ct=default)=>Task.FromResult(Saved.SingleOrDefault(x=>x.PropuestaId==id));
        public Task UpdateAsync(Propuesta p,CancellationToken ct=default)=>throw new NotSupportedException();
        public Task DeleteAsync(int id,CancellationToken ct=default)=>throw new NotSupportedException();
    }
}
