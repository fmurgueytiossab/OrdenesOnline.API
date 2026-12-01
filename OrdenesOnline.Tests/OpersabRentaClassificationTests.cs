using Microsoft.EntityFrameworkCore;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline.Tests.TestDoubles;

namespace OrdenesOnline.Tests;

public sealed class OpersabRentaClassificationTests
{
    [LocalDbFact]
    public async Task ProposalRentUsesOnlyConfirmedTivalAndRejectsUnknownInactiveOrAmbiguousValues()
    {
        await RepresentantesPersistenceTests.WithDatabase(async connection=>
        {
            await using(var command=connection.CreateCommand())
            {
                command.CommandText="""
                    CREATE TABLE dbo.valores(cosabval varchar(6) PRIMARY KEY,mnemo varchar(50),tival varchar(2),estado char(1),comon char(2) NOT NULL DEFAULT '01');
                    INSERT dbo.valores(cosabval,mnemo,tival,estado) VALUES
                    ('000001','TIPO1','1','0'),('000002','TIPO2','2','0'),
                    ('000008','TIPO8','8','0'),('000009','TIPO9','9','0'),
                    ('000007','TIPO7','7','0'),('000010','TIPOQ','Q','0'),
                    ('000011','TIPOE','E','0'),('000012','TIPOM','M','0'),
                    ('000013','INACTIVO','1','9'),('000014','AMBIGUO','1','0'),('000015','AMBIGUO','8','0');
                    UPDATE dbo.valores SET comon='02' WHERE cosabval IN ('000002','000015');
                    """;
                await command.ExecuteNonQueryAsync();
            }
            await using var db=new OpersabDbContext(new DbContextOptionsBuilder<OpersabDbContext>().UseSqlServer(connection.ConnectionString).Options);
            var repository=new OpersabRepresentantesRepository(db);
            var valorRepository = new ValorRepository(db);
            var catalog=(await valorRepository.GetAllAsync()).ToArray();
            Assert.Equal(new[]{"1","2","8","9"},catalog.Select(x=>x.Tival).Distinct().Order().ToArray());
            Assert.DoesNotContain(catalog,x=>x.Mnemo is "TIPO7" or "TIPOQ" or "TIPOE" or "TIPOM" or "INACTIVO");
            Assert.Equal(6,catalog.Length); // Cuatro tipos válidos y dos registros del caso ambiguo.
            var monedas = await new OrdenesOnline.Application.Services.ValorService(valorRepository)
                .MonedasPorTickerAsync(["TIPO1", "TIPO2", "AMBIGUO", "INACTIVO"], default);
            Assert.Equal("PEN", monedas["TIPO1"]);
            Assert.Equal("USD", monedas["TIPO2"]);
            Assert.False(monedas.ContainsKey("AMBIGUO"));
            Assert.False(monedas.ContainsKey("INACTIVO"));
            foreach(var (mnemo,renta) in new[]{("TIPO1","RV"),("TIPO2","RV"),("TIPO8","RF"),("TIPO9","RF")})
                Assert.Equal(renta,(await repository.InstrumentoAsync(mnemo,default)).Renta);
            foreach(var mnemo in new[]{"TIPO7","TIPOQ","TIPOE","TIPOM","INACTIVO","AMBIGUO","NO_EXISTE"})
                Assert.Equal(400,(await Assert.ThrowsAsync<RepresentantesBusinessException>(()=>repository.InstrumentoAsync(mnemo,default))).StatusCode);
        });
    }
}
