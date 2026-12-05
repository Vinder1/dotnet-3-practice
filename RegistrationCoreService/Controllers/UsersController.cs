using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RegistrationCoreService.DTOs;
using RegistrationCoreService.Services;

namespace RegistrationCoreService.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UsersController(IUserService userService) : ControllerBase
{
    [HttpPost("me")]
    public async Task<IActionResult> GetOrCreateCurrent()
        => Ok(await userService.GetOrCreateFromPrincipalAsync(User));

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] FilterUsersRequest filter)
        => Ok(await userService.GetUsersAsync(filter));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
        => Ok(await userService.GetByIdAsync(id));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request)
        => Ok(await userService.UpdateAsync(id, request));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
        => await userService.DeleteAsync(id) ? NoContent() : NotFound();
}
