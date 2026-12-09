using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Locaccessum.Api.Contracts.Equipment;
using Locaccessum.Domain.Entities;
using Locaccessum.Domain.Enums;
using Locaccessum.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Locaccessum.Tests.Api;

[Collection("db")]
public class EquipmentTests(PostgresFixture fx) : IntegrationTest(fx)
{
    [Fact]
    public async Task Create_stores_plain_informations_verbatim_and_defaults_status_active()
    {
        var (_, ownerToken) = await Register("owner-eq1@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam1");
        var ownerClient = await AuthedClient(ownerToken);

        var res = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment",
            new { name = "Projecteur", reference = "EPSON-EB", informations = "Tension < 230V, garder au sec." });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await res.Content.ReadFromJsonAsync<EquipmentResponse>();
        body!.Informations.Should().Be("Tension < 230V, garder au sec.");
        body.Status.Should().Be("Active");
    }

    /// <summary>
    /// Security review finding: this field was stored and echoed back verbatim with no sanitization.
    /// The current React frontend happens to render it as inert text today, but the API itself
    /// shouldn't rely on every future consumer getting that right — tags are stripped at write time
    /// (inner text kept, so "&lt;b&gt;220V&lt;/b&gt;" becomes "220V" rather than being rejected).
    /// </summary>
    [Fact]
    public async Task Create_strips_html_tags_from_informations()
    {
        var (_, ownerToken) = await Register("owner-eq10@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam10");
        var ownerClient = await AuthedClient(ownerToken);

        var res = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment",
            new { name = "Projecteur", reference = "EPSON-EB", informations = "<script>alert(document.cookie)</script>" });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await res.Content.ReadFromJsonAsync<EquipmentResponse>();
        body!.Informations.Should().Be("alert(document.cookie)");
    }

    [Fact]
    public async Task Patch_strips_html_tags_from_informations()
    {
        var (_, ownerToken) = await Register("owner-eq11@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam11");
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Camera", reference = "SONY-A7" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        var patch = await ownerClient.PatchAsJsonAsync($"/api/equipment/{eq!.Id}", new { informations = "<img src=x onerror=alert(1)>Notes" });
        patch.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await patch.Content.ReadFromJsonAsync<EquipmentResponse>();
        body!.Informations.Should().Be("Notes");
    }

    [Fact]
    public async Task Member_cannot_create_equipment()
    {
        var (_, ownerToken) = await Register("owner-eq2@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam2");
        var (_, memberToken) = await AddMemberAsync(invId, "member-eq2@x.io", MembershipRole.Member);
        var memberClient = await AuthedClient(memberToken);

        var res = await memberClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment",
            new { name = "Perceuse", reference = "BOSCH-1" });
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Non_member_cannot_list_equipment()
    {
        var (_, ownerToken) = await Register("owner-eq9@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam9");
        var (_, strangerToken) = await Register("stranger-eq9@x.io");
        var strangerClient = await AuthedClient(strangerToken);

        var res = await strangerClient.GetAsync($"/api/inventories/{invId}/equipment");
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ListForInventory_with_take_1_returns_one_item()
    {
        var (_, ownerToken) = await Register("owner-eq12@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam12");
        var ownerClient = await AuthedClient(ownerToken);
        await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Perceuse", reference = "BOSCH-1" });
        await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Scie", reference = "DEWALT-2" });

        var res = await ownerClient.GetAsync($"/api/inventories/{invId}/equipment?take=1");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<List<EquipmentResponse>>();
        body.Should().HaveCount(1);
    }

    [Fact]
    public async Task Get_equipment_by_id_as_member_succeeds()
    {
        var (_, ownerToken) = await Register("owner-eq3@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam3");
        var (_, memberToken) = await AddMemberAsync(invId, "member-eq3@x.io", MembershipRole.Member);
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Camera", reference = "SONY-A7" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        var memberClient = await AuthedClient(memberToken);
        var get = await memberClient.GetAsync($"/api/equipment/{eq!.Id}");
        get.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_equipment_by_id_as_non_member_is_403()
    {
        var (_, ownerToken) = await Register("owner-eq4@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam4");
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Casque VR", reference = "META-Q3" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        var (_, strangerToken) = await Register("stranger-eq4@x.io");
        var strangerClient = await AuthedClient(strangerToken);
        var get = await strangerClient.GetAsync($"/api/equipment/{eq!.Id}");
        get.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Patch_status_to_retired_succeeds()
    {
        var (_, ownerToken) = await Register("owner-eq5@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam5");
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Fourgon", reference = "RENAULT-M" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        var patch = await ownerClient.PatchAsJsonAsync($"/api/equipment/{eq!.Id}", new { status = "Retired" });
        patch.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await patch.Content.ReadFromJsonAsync<EquipmentResponse>();
        updated!.Status.Should().Be("Retired");
    }

    [Fact]
    public async Task Non_admin_cannot_patch_equipment()
    {
        var (_, ownerToken) = await Register("owner-eq6@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam6");
        var (_, memberToken) = await AddMemberAsync(invId, "member-eq6@x.io", MembershipRole.Member);
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Tablette", reference = "IPAD-10" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        var memberClient = await AuthedClient(memberToken);
        var patch = await memberClient.PatchAsJsonAsync($"/api/equipment/{eq!.Id}", new { status = "Maintenance" });
        patch.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_with_reservation_is_409()
    {
        var (_, ownerToken) = await Register("owner-eq7@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam7");
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Drone", reference = "DJI-M1" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        // Seed a reservation directly (booking API doesn't exist until Tasks 18/19)
        await using (var seedDb = Fixture.NewDbContext())
        {
            seedDb.Reservations.Add(new Reservation
            {
                Id = Guid.CreateVersion7(),
                EquipmentId = eq!.Id,
                UserId = (await seedDb.Users.FirstAsync()).Id,
                StartsAt = DateTimeOffset.UtcNow.AddDays(1),
                EndsAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(2),
                Status = ReservationStatus.Confirmed,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await seedDb.SaveChangesAsync();
        }

        var delete = await ownerClient.DeleteAsync($"/api/equipment/{eq!.Id}");
        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await delete.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("code").GetString().Should().Be("EQUIPMENT_HAS_RESERVATIONS");
    }

    [Fact]
    public async Task Delete_without_reservation_succeeds()
    {
        var (_, ownerToken) = await Register("owner-eq8@x.io");
        var invId = await CreateInventory(ownerToken, "EqTeam8");
        var ownerClient = await AuthedClient(ownerToken);
        var create = await ownerClient.PostAsJsonAsync($"/api/inventories/{invId}/equipment", new { name = "Micro", reference = "SHURE-SM7" });
        var eq = await create.Content.ReadFromJsonAsync<EquipmentResponse>();

        var delete = await ownerClient.DeleteAsync($"/api/equipment/{eq!.Id}");
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var get = await ownerClient.GetAsync($"/api/equipment/{eq!.Id}");
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
