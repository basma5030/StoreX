using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace StoreX.Api.Modules.Identity.Application;

public sealed class PermissionPolicyProvider
    : DefaultAuthorizationPolicyProvider
{
    public PermissionPolicyProvider(
        IOptions<AuthorizationOptions> options)
        : base(options)
    {
    }

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(
        string policyName)
    {
        var policy = await base.GetPolicyAsync(policyName);

        if (policy is not null)
            return policy;

        if (!policyName.StartsWith(
            IdentityAuthorization.PermissionPrefix))
        {
            return null;
        }

        var permissionCode = policyName[
            IdentityAuthorization.PermissionPrefix.Length..];

        var policyBuilder = new AuthorizationPolicyBuilder();
        policyBuilder.AddRequirements(
            new PermissionRequirement(permissionCode));

        return policyBuilder.Build();
    }
}
