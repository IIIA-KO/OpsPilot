using Microsoft.AspNetCore.Identity;
using OpsPilot.Domain;
using OpsPilot.Domain.Accounts;
using OpsPilot.Infrastructure.Accounts;

namespace OpsPilot.Infrastructure.Tests;

public sealed class IdentityErrorTests
{
    [Fact]
    public void From_ShouldNotExposeAnUnknownIdentityCodeOrText()
    {
        var result = IdentityResult.Failed(
            new IdentityError { Code = "InvalidUserName", Description = "Username 'carol@example.test' is invalid." });

        ValidationError error = Assert.IsType<ValidationError>(IdentityErrors.From(result, 12));

        Assert.Equal(AccountErrors.Rejected, Assert.Single(error.Errors));
    }
}
