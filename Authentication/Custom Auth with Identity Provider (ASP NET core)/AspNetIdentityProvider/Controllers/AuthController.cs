using AspNetIdentityProvider.DBContext;
using AspNetIdentityProvider.Models;
using AspNetIdentityProvider.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace AspNetIdentityProvider.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly RefreshTokenService _refreshTokenService;
        private readonly TokenService _tokenService;

        public AuthController(
            UserManager<ApplicationUser> userManager,
            ApplicationDbContext context,
            RefreshTokenService refreshTokenService,
            TokenService tokenService)
        {
            _userManager = userManager;
            _context = context;
            _refreshTokenService = refreshTokenService;
            _tokenService = tokenService;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register(Models.RegisterRequest request)
        {
            var user = new ApplicationUser
            {
                UserName = request.Email,
                Email = request.Email,
                FirstName = request.FirstName,
                LastName = request.LastName
            };

            var result = await _userManager.CreateAsync(
                user,
                request.Password
            );

            if (!result.Succeeded)
            {
                return BadRequest(result.Errors);
            }

            return Ok(new
            {
                Message = "User registered successfully"
            });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(Models.LoginRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);

            if (user == null || !user.IsActive)
                return Unauthorized("Invalid credentials.");

            var passwordValid = await _userManager.CheckPasswordAsync(
                user, request.Password);

            if (!passwordValid)
                return Unauthorized("Invalid credentials.");

            var roles = await _userManager.GetRolesAsync(user);

            // Generate access token
            var accessToken = _tokenService.GenerateAccessToken(
                user, roles);

            // Generate refresh token
            var refreshToken = _refreshTokenService.GenerateToken();

            var refreshTokenHash =
                _refreshTokenService.HashToken(refreshToken);

            var refreshTokenEntity = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = refreshTokenHash,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(7)
            };

            _context.RefreshTokens.Add(refreshTokenEntity);

            await _context.SaveChangesAsync();

            // Store refresh token in HttpOnly cookie
            Response.Cookies.Append(
                "refreshToken",
                refreshToken,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Strict,
                    Expires = refreshTokenEntity.ExpiresAt,
                    Path = "/api/auth"
                });

            return Ok(new
            {
                AccessToken = accessToken,
                ExpiresIn = 1800
            });
        }

        [HttpPost("refresh")]
        public async Task<IActionResult> Refresh()
        {
            if (!Request.Cookies.TryGetValue(
                "refreshToken", out var refreshToken))
            {
                return Unauthorized();
            }

            var tokenHash = _refreshTokenService.HashToken(refreshToken);

            var existingToken = await _context.RefreshTokens
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.TokenHash == tokenHash);

            if (existingToken == null ||
                existingToken.IsRevoked ||
                existingToken.ExpiresAt <= DateTime.UtcNow ||
                existingToken.User == null ||
                !existingToken.User.IsActive)
            {
                Response.Cookies.Delete("refreshToken",
                    new CookieOptions { Path = "/api/auth" });

                return Unauthorized("Invalid refresh token.");
            }

            var user = existingToken.User;

            // Generate new tokens
            var roles = await _userManager.GetRolesAsync(user);

            var newAccessToken = _tokenService.GenerateAccessToken(
                user, roles);

            var newRefreshToken = _refreshTokenService.GenerateToken();

            var newRefreshTokenHash =
                _refreshTokenService.HashToken(newRefreshToken);

            var now = DateTime.UtcNow;

            // Revoke the old refresh token
            existingToken.RevokedAt = now;
            existingToken.ReplacedByTokenHash = newRefreshTokenHash;

            // Save the new refresh token
            var newTokenEntity = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = newRefreshTokenHash,
                CreatedAt = now,
                ExpiresAt = now.AddDays(7)
            };

            _context.RefreshTokens.Add(newTokenEntity);

            await _context.SaveChangesAsync();

            // Replace the old cookie
            Response.Cookies.Append(
                "refreshToken",
                newRefreshToken,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Strict,
                    Expires = newTokenEntity.ExpiresAt,
                    Path = "/api/auth"
                });

            return Ok(new
            {
                AccessToken = newAccessToken,
                ExpiresIn = 1800
            });
        }

        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            if (Request.Cookies.TryGetValue(
                "refreshToken", out var refreshToken))
            {
                var tokenHash =
                    _refreshTokenService.HashToken(refreshToken);

                var token = await _context.RefreshTokens
                    .FirstOrDefaultAsync(x => x.TokenHash == tokenHash);

                if (token != null && !token.IsRevoked)
                {
                    token.RevokedAt = DateTime.UtcNow;

                    await _context.SaveChangesAsync();
                }
            }

            Response.Cookies.Delete("refreshToken",
                new CookieOptions { Path = "/api/auth" });

            return Ok(new { Message = "Logged out successfully." });
        }
    }
}
