using AspNetIdentityProvider.Models;
using Microsoft.AspNetCore.Identity;

namespace AspNetIdentityProvider.Services
{
    public class RoleService
    {
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<ApplicationUser> _userManager;

        public RoleService(RoleManager<IdentityRole> roleManager, UserManager<ApplicationUser> userManager)
        {
            _roleManager = roleManager;
            _userManager = userManager;
        }

        public async Task CreateRolesAsync()
        {
            string[] roles = { "Admin", "DBA", "Viewer" };

            foreach (var role in roles)
            {
                if (!await _roleManager.RoleExistsAsync(role))
                {
                    await _roleManager.CreateAsync(
                        new IdentityRole(role));
                }
            }
        }

        public async Task CreateRoleAsync(string role)
        {
            if (await _roleManager.RoleExistsAsync(role))
                throw new InvalidOperationException("Role already exists");

            await _roleManager.CreateAsync(new IdentityRole(role));
        }

        public async Task<List<IdentityRole>> GetAllRolesAsync()
        {
            return _roleManager.Roles.ToList();
        }

        public async Task DeleteRoleAsync(string role)
        {
            if (!await _roleManager.RoleExistsAsync(role))
                throw new InvalidOperationException("Unable to delete, role not found");

            await _roleManager.DeleteAsync(new IdentityRole(role));
        }

        public async Task AssignRoleToUserAsync(ApplicationUser user, string role)
        {
            await _userManager.AddToRoleAsync(user, role);
        }
    }
}
