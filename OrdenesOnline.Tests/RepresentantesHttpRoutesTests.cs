using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrdenesOnline_API.Features.Authentication;

namespace OrdenesOnline.Tests;

public sealed class RepresentantesHttpRoutesTests
{
    [Theory]
    [InlineData(typeof(GruposRepresentantesController), "Update", "{grupoId:int}")]
    [InlineData(typeof(GruposRepresentantesController), "Member", "{grupoId:int}/miembros/{representanteId:int}")]
    [InlineData(typeof(ReglasResponsablesAdministracionController), "Save", "{titularId:int}/{renta}/{accion}")]
    [InlineData(typeof(AdministracionRepresentantesController), "Editar", "{representanteId:int}")]
    public void AdministrativeWritesSupportPostWithoutRemovingPutOrAdminAuthorization(Type controller, string methodName, string route)
    {
        var method=controller.GetMethod(methodName)!;
        Assert.Equal(route,Assert.Single(method.GetCustomAttributes(typeof(HttpPostAttribute),false).Cast<HttpPostAttribute>()).Template);
        Assert.Equal(route,Assert.Single(method.GetCustomAttributes(typeof(HttpPutAttribute),false).Cast<HttpPutAttribute>()).Template);
        Assert.Equal("AdministrarRepresentantes",Assert.Single(controller.GetCustomAttributes(typeof(AuthorizeAttribute),true).Cast<AuthorizeAttribute>()).Policy);
    }
}
