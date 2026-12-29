using System.Net.Http.Json;

namespace Library.IntegrationTests;

/// <summary>End-to-end scenarios through the HTTP API, crossing every module.</summary>
public sealed class LibraryScenarioTests(LibraryApiFactory factory) : IClassFixture<LibraryApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Section_can_only_be_supervised_by_a_director_or_section_supervisor()
    {
        var supervisor = await HireAsync("SectionSupervisor");
        var librarian = await HireAsync("Librarian");
        var section = await CreateSectionAsync();

        var updated = await _client.PutOkAsync($"/api/sections/{section}/supervisor", new { staffId = supervisor.Id });
        Assert.Equal(supervisor.Name, updated["supervisorName"]!.GetValue<string>());

        using var response = await _client.PutAsJsonAsync($"/api/sections/{section}/supervisor", new { staffId = librarian.Id });
        Assert.Equal(System.Net.HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Borrow_return_late_and_pay_fine()
    {
        var librarian = await HireAsync("Librarian");
        var book = await AddBookAsync(await CreateSectionAsync(), copies: 1, minimum: 1);
        var copyId = book["copies"]![0]!.Id();
        var member = await RegisterMemberAsync("Regular");
        var otherMember = await RegisterMemberAsync("Regular");

        var loan = await _client.PostOkAsync("/api/loans", new { copyId, memberId = member, staffId = librarian.Id });
        Assert.Equal("Active", loan["status"]!.GetValue<string>());

        // The only copy is out, so nobody else can borrow it.
        await _client.PostRejectedAsync("/api/loans", new { copyId, memberId = otherMember, staffId = librarian.Id }, "loan.copy_not_available");

        // Regular plan: 14 days. Come back 17 days later → 3 days late × 5 = 15.
        factory.Clock.Advance(TimeSpan.FromDays(17));
        var overdue = await _client.GetOkAsync($"/api/loans?status=Overdue&memberId={member}");
        Assert.Single(overdue.AsArray());

        var returned = await _client.PostOkAsync($"/api/loans/{loan.Id()}/return", new { staffId = librarian.Id });
        Assert.Equal(15m, returned["fineAmount"]!.GetValue<decimal>());

        var history = await _client.GetOkAsync($"/api/members/{member}/loans");
        Assert.Equal(15m, history["outstandingFines"]!.GetValue<decimal>());

        await _client.PostOkAsync($"/api/loans/{loan.Id()}/pay-fine");
        history = await _client.GetOkAsync($"/api/members/{member}/loans");
        Assert.Equal(0m, history["outstandingFines"]!.GetValue<decimal>());

        var copy = await _client.GetOkAsync($"/api/copies/{copyId}");
        Assert.Equal("Available", copy["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Student_cannot_hold_more_than_three_books()
    {
        var librarian = await HireAsync("Librarian");
        var book = await AddBookAsync(await CreateSectionAsync(), copies: 4, minimum: 1);
        var student = await RegisterMemberAsync("Student");
        var copies = book["copies"]!.AsArray().Select(c => c!.Id()).ToList();

        foreach (var copyId in copies.Take(3))
            await _client.PostOkAsync("/api/loans", new { copyId, memberId = student, staffId = librarian.Id });

        await _client.PostRejectedAsync("/api/loans", new { copyId = copies[3], memberId = student, staffId = librarian.Id }, "loan.limit_reached");
    }

    [Fact]
    public async Task Suspended_member_cannot_borrow()
    {
        var librarian = await HireAsync("Librarian");
        var book = await AddBookAsync(await CreateSectionAsync(), copies: 1, minimum: 1);
        var member = await RegisterMemberAsync("Premium");
        await _client.PostOkAsync($"/api/members/{member}/suspend", new { reason = "Damaged two books" });

        await _client.PostRejectedAsync("/api/loans",
            new { copyId = book["copies"]![0]!.Id(), memberId = member, staffId = librarian.Id }, "loan.member_suspended");
    }

    [Fact]
    public async Task Student_can_renew_once_only()
    {
        var librarian = await HireAsync("Librarian");
        var book = await AddBookAsync(await CreateSectionAsync(), copies: 1, minimum: 1);
        var student = await RegisterMemberAsync("Student");
        var loan = await _client.PostOkAsync("/api/loans", new { copyId = book["copies"]![0]!.Id(), memberId = student, staffId = librarian.Id });

        var renewed = await _client.PostOkAsync($"/api/loans/{loan.Id()}/renew");
        Assert.Equal(1, renewed["renewalCount"]!.GetValue<int>());

        await _client.PostRejectedAsync($"/api/loans/{loan.Id()}/renew", null, "loan.max_renewals");
    }

    [Fact]
    public async Task Shortage_is_reported_then_fixed_by_a_purchase_order()
    {
        var supervisor = await HireAsync("SectionSupervisor");
        var librarian = await HireAsync("Librarian");
        var book = await AddBookAsync(await CreateSectionAsync(), copies: 1, minimum: 3);
        var bookId = book.Id();

        var suggestions = await _client.GetOkAsync("/api/purchase-orders/suggestions");
        var suggestion = suggestions.AsArray().Single(s => s!.Id("bookId") == bookId)!;
        Assert.Equal(2, suggestion["suggestedQuantity"]!.GetValue<int>());

        var order = new { supplierName = "Dar El Shorouk", staffId = supervisor.Id, lines = new[] { new { bookId, quantity = 2, unitPrice = 120m } } };

        // A librarian is not allowed to spend the budget.
        await _client.PostRejectedAsync("/api/purchase-orders", order with { staffId = librarian.Id }, "purchase_order.not_allowed");

        var created = await _client.PostOkAsync("/api/purchase-orders", order);
        Assert.Equal(240m, created["total"]!.GetValue<decimal>());

        await _client.PostOkAsync($"/api/purchase-orders/{created.Id()}/submit");
        var received = await _client.PostOkAsync($"/api/purchase-orders/{created.Id()}/receive");
        Assert.Equal("Received", received["status"]!.GetValue<string>());

        // The Catalog module handled the PurchaseOrderReceived event and shelved the new copies.
        var updated = await _client.GetOkAsync($"/api/books/{bookId}");
        Assert.Equal(3, updated["totalCopies"]!.GetValue<int>());

        var shortages = await _client.GetOkAsync("/api/inventory?onlyShortages=true");
        Assert.DoesNotContain(shortages.AsArray(), s => s!.Id("bookId") == bookId);
    }

    [Fact]
    public async Task Invalid_input_returns_400_problem_details()
    {
        await _client.PostRejectedAsync("/api/members", new { fullName = "", email = "x@y.com", type = "Student" }, "validation");
    }

    private async Task<(Guid Id, string Name)> HireAsync(string role)
    {
        var name = $"{role} {Guid.NewGuid():N}"[..20];
        var staff = await _client.PostOkAsync("/api/staff", new { fullName = name, email = $"{Guid.NewGuid():N}@library.test", role });
        return (staff.Id(), name);
    }

    private async Task<Guid> CreateSectionAsync()
        => (await _client.PostOkAsync("/api/sections", new { name = $"Section {Guid.NewGuid():N}"[..20], location = "Floor 1" })).Id();

    private async Task<System.Text.Json.Nodes.JsonNode> AddBookAsync(Guid sectionId, int copies, int minimum)
    {
        var isbn = string.Concat(Enumerable.Range(0, 13).Select(_ => Random.Shared.Next(10)));
        return await _client.PostOkAsync("/api/books", new
        {
            isbn, title = "Clean Architecture", author = "Robert C. Martin", sectionId,
            minimumCopies = minimum, initialCopies = copies,
        });
    }

    private async Task<Guid> RegisterMemberAsync(string type)
        => (await _client.PostOkAsync("/api/members", new { fullName = "Test Member", email = $"{Guid.NewGuid():N}@mail.test", type })).Id();
}
