using Ardalis.Specification;
using GameOver.ArchitectureTests.Fixtures.Billing.Contracts;
using GameOver.ArchitectureTests.Fixtures.Billing.Domain;
using Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace GameOver.ArchitectureTests.Fixtures.Shop.Domain;

public sealed class CleanDomain;

public sealed class EfDomain
{
    public DbContext? Context { get; set; }
}

public sealed class AspNetDomain
{
    public HttpContext? Context { get; set; }
}

public sealed class SpecificationDomain
{
    public ISpecification<string>? Specification { get; set; }
}

public sealed class MediatorDomain
{
    public IMessage? Message { get; set; }
}

public sealed class CrossModuleDomain
{
    public BillingEntity? Other { get; set; }
}

public sealed class ContractsDomain
{
    public IBillingContract? Contract { get; set; }
}
