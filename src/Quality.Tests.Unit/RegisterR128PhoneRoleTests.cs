using System.Net;
using Quality.Core.Common;
using Quality.Core.Dtos;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>R128 L20: the phone app opens and saves a user of every role the server knows (R127: HOD and Management users could not be opened).</summary>
public sealed partial class MobileViewModelTests
{
    [Theory]
    [InlineData("PlantQualityManager")]
    [InlineData("Management")]
    [InlineData("SomethingNewer")]
    public async Task R128_L20_a_register_role_user_can_be_edited_and_keeps_the_role(string role)
    {
        await SignInAsync("Administrator", 1);
        var user = new AdminUserDto(8, "E8", "e8", "Old name", role, new[] { Shop.Id }, new[] { "GDC" }, true, DateTime.UtcNow, "v1");
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath == "/api/shops" ? Json(HttpStatusCode.OK, new List<ShopDto> { Shop }) : Json(HttpStatusCode.OK, user));
        var vm = new UserEditorViewModel(_api, _nav);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["editUser"] = user });
        Assert.Equal(role, vm.SelectedRole.Value);
        vm.DisplayName = "New name";
        _http.Calls.Clear();
        await vm.SaveAsync();
        Assert.Null(vm.ErrorMessage);
        Assert.Contains($"\"role\":\"{role}\"", Assert.Single(_http.Calls, c => c.Method == HttpMethod.Put).Body);
    }

    [Fact]
    public void R128_L20_the_phone_offers_every_role_of_the_server() =>
        Assert.Equal(RoleNames.All.Order(), UserRoles.All.Select(r => r.Value).Order());
}
