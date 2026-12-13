using Fleet.Core;
using Fleet.Data;
using Fleet.Presentation;
using Fleet.Presentation.I18n;
using Fleet.Presentation.ViewModels;
using Fleet.Tests.Helpers;

namespace Fleet.Tests;

public class RequestsTests
{
    private static readonly Instant Start = new(2026, 8, 2, 10, 0, 0, TimeSpan.Zero);

    private sealed class Rig : IAsyncDisposable
    {
        private readonly StoreFixture _db;
        private int _counter;

        private Rig(StoreFixture db, FleetStore store, Session session)
        {
            _db = db;
            Store = store;
            Session = session;
            Clock = new FakeClock(Start);
            Launcher = new FakeLauncher();
            State = new AppState { Settings = Builders.ValidSettings(), Store = store };
            Details = new RequestDetailsViewModel(session, State, store, Clock, Launcher);
            Requests = new RequestsViewModel(session, State, store, Details);
        }

        public FleetStore Store { get; }

        public Session Session { get; }

        public FakeClock Clock { get; }

        public FakeLauncher Launcher { get; }

        public AppState State { get; }

        public RequestDetailsViewModel Details { get; }

        public RequestsViewModel Requests { get; }

        public static async Task<Rig> Create(Role role = Role.Mechanic)
        {
            var db = await StoreFixture.Create();
            var store = await db.OpenStore();
            var session = new Session();
            session.SignIn((await store.CreateUser(new NewUser("root", "Root", role), "hash", Start)).Value!);
            return new Rig(db, store, session);
        }

        public async Task<Vehicle> Car(string number = "31") =>
            (await Store.CreateVehicle(new VehicleInput(number, "P" + number, "Make", "Model", null, null), Start)).Value!;

        public async Task<Category> Cat(string name = "Brakes") => (await Store.CreateCategory(name)).Value!;

        // Adds one request and returns its id. The description is unique, so the id is found by searching it.
        public async Task<long> Add(Vehicle car, Category category, string? description = null, Urgency urgency = Urgency.Medium, Instant? at = null, string? link = null)
        {
            var text = description ?? "request" + (++_counter).ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
            await Store.InsertImported(new[] { new ImportedRequest(Guid.NewGuid().ToString("N"), 2, car.Id, category.Id, text, urgency, link, at ?? Start) }, Start);
            var page = await Store.ListRequests(new RequestFilter(null, false, null, null, text, 1));
            return page.Items.Single().Id;
        }

        // Moves a request along the given statuses through the store, with the texts the transitions ask for.
        public async Task Move(long id, params RequestStatus[] path)
        {
            foreach (var to in path)
            {
                var changed = await Store.ChangeStatus(
                    id,
                    new StatusChangeInput(
                        Session.User!.Id,
                        to,
                        to == RequestStatus.NeedsRepair ? "diagnosis" : null,
                        to == RequestStatus.Checking ? "work" : null,
                        null,
                        to == RequestStatus.Rejected ? "reason" : null),
                    Clock.Now);
                Assert.Equal(StoreStatus.Ok, changed.Status);
            }
        }

        public async Task<RequestStatus> StatusOf(long id) => (await Store.GetRequest(id))!.Request.Status;

        public async ValueTask DisposeAsync()
        {
            await Store.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    private static readonly RequestStatus[] ToDiagnosing = [RequestStatus.Accepted, RequestStatus.Diagnosing];
    private static readonly RequestStatus[] ToClosed = [RequestStatus.Accepted, RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair, RequestStatus.Checking, RequestStatus.Closed];

    private static string T(MessageKey key) => Translator.T(Locale.Ru, key);

    [Theory]
    [InlineData(Role.Mechanic)]
    [InlineData(Role.Admin)]
    public async Task S4_1_Mechanic_and_admin_open_the_list_and_see_the_open_requests_by_default(Role role)
    {
        await using var rig = await Rig.Create(role);
        var car = await rig.Car();
        var category = await rig.Cat();
        var open = await rig.Add(car, category);
        var closed = await rig.Add(car, category);
        var rejected = await rig.Add(car, category);
        await rig.Move(closed, ToClosed);
        await rig.Move(rejected, RequestStatus.Rejected);

        var result = await rig.Requests.Refresh();

        Assert.True(result.Ok);
        Assert.Equal(new[] { open }, rig.Requests.Items.Select(i => i.Id).ToArray());
        Assert.Same(rig.Requests.StatusOptions[0], rig.Requests.StatusFilter);
    }

    [Fact]
    public async Task S4_1_The_status_urgency_and_category_filters_narrow_the_list()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var brakes = await rig.Cat("Brakes");
        var engine = await rig.Cat("Engine");
        var low = await rig.Add(car, brakes, urgency: Urgency.Low);
        var high = await rig.Add(car, engine, urgency: Urgency.High);
        var accepted = await rig.Add(car, brakes, urgency: Urgency.High);
        var rejected = await rig.Add(car, engine);
        await rig.Move(accepted, RequestStatus.Accepted);
        await rig.Move(rejected, RequestStatus.Rejected);
        await rig.Requests.Refresh();

        async Task<long[]> Ids() => (await rig.Requests.Refresh()).Ok ? rig.Requests.Items.Select(i => i.Id).Order().ToArray() : [];

        rig.Requests.StatusFilter = rig.Requests.StatusOptions.Single(o => o.Title == T(MessageKey.Requests_FilterAll));
        Assert.Equal(new[] { low, high, accepted, rejected }.Order().ToArray(), await Ids());

        rig.Requests.StatusFilter = rig.Requests.StatusOptions.Single(o => o.Title == T(MessageKey.Status_Rejected));
        Assert.Equal(new[] { rejected }, await Ids());

        rig.Requests.StatusFilter = rig.Requests.StatusOptions.Single(o => o.Title == T(MessageKey.Status_Accepted));
        Assert.Equal(new[] { accepted }, await Ids());

        rig.Requests.StatusFilter = rig.Requests.StatusOptions[0];
        rig.Requests.UrgencyFilter = rig.Requests.UrgencyOptions.Single(o => o.Value == Urgency.High);
        Assert.Equal(new[] { high, accepted }.Order().ToArray(), await Ids());

        rig.Requests.CategoryFilter = rig.Requests.CategoryOptions.Single(o => o.Id == engine.Id);
        Assert.Equal(new[] { high }, await Ids());
    }

    [Fact]
    public async Task S4_1_A_filter_that_the_combo_box_clears_is_ignored_and_a_renamed_category_keeps_its_choice()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var brakes = await rig.Cat("Brakes");
        await rig.Add(car, brakes);
        await rig.Requests.Refresh();
        rig.Requests.CategoryFilter = rig.Requests.CategoryOptions.Single(o => o.Id == brakes.Id);
        var chosen = rig.Requests.CategoryFilter;

        rig.Requests.StatusFilter = null!;
        rig.Requests.UrgencyFilter = null!;
        rig.Requests.CategoryFilter = null!;
        await rig.Store.RenameCategory(brakes.Id, "Brake system");
        await rig.Requests.Refresh();

        Assert.Same(rig.Requests.StatusOptions[0], rig.Requests.StatusFilter);
        Assert.NotSame(chosen, rig.Requests.CategoryFilter);
        Assert.Equal("Brake system", rig.Requests.CategoryFilter.Title);
        Assert.Equal(brakes.Id, rig.Requests.CategoryFilter.Id);
        Assert.Single(rig.Requests.Items);
    }

    [Fact]
    public async Task S4_2_Open_requests_go_by_urgency_then_time_then_number_and_closed_ones_newest_first()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        var lowEarly = await rig.Add(car, category, urgency: Urgency.Low, at: Start.AddHours(-5));
        var highLate = await rig.Add(car, category, urgency: Urgency.High, at: Start.AddHours(-1));
        var highEarly = await rig.Add(car, category, urgency: Urgency.High, at: Start.AddHours(-3));
        var mediumSameA = await rig.Add(car, category, urgency: Urgency.Medium, at: Start.AddHours(-2));
        var mediumSameB = await rig.Add(car, category, urgency: Urgency.Medium, at: Start.AddHours(-2));

        await rig.Requests.Refresh();

        Assert.Equal(new[] { highEarly, highLate, mediumSameA, mediumSameB, lowEarly }, rig.Requests.Items.Select(i => i.Id).ToArray());

        await rig.Move(lowEarly, ToClosed);
        await rig.Move(highLate, ToClosed);
        await rig.Move(mediumSameA, ToClosed);
        await rig.Move(mediumSameB, ToClosed);
        rig.Requests.StatusFilter = rig.Requests.StatusOptions.Single(o => o.Title == T(MessageKey.Status_Closed));
        await rig.Requests.Refresh();

        Assert.Equal(new[] { highLate, mediumSameB, mediumSameA, lowEarly }, rig.Requests.Items.Select(i => i.Id).ToArray());
    }

    [Fact]
    public async Task S4_2_A_page_holds_20_rows_and_the_pager_stops_at_both_ends()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        var rows = Enumerable.Range(0, 45)
            .Select(i => new ImportedRequest("key" + i, 2 + i, car.Id, category.Id, "row" + i, Urgency.Medium, null, Start.AddMinutes(i)))
            .ToList();
        await rig.Store.InsertImported(rows, Start);

        await rig.Requests.Refresh();

        Assert.Equal(20, rig.Requests.Items.Count);
        Assert.Equal((1, 3), (rig.Requests.PageNumber, rig.Requests.PageCount));
        Assert.False(rig.Requests.PreviousCommand.CanExecute(null));
        Assert.True(rig.Requests.NextCommand.CanExecute(null));
        Assert.False((await rig.Requests.PreviousPage()).Ok);

        Assert.True((await rig.Requests.NextPage()).Ok);
        Assert.True((await rig.Requests.NextPage()).Ok);

        Assert.Equal(5, rig.Requests.Items.Count);
        Assert.Equal(3, rig.Requests.PageNumber);
        Assert.True(rig.Requests.PreviousCommand.CanExecute(null));
        Assert.False(rig.Requests.NextCommand.CanExecute(null));
        Assert.False((await rig.Requests.NextPage()).Ok);
        Assert.Equal(3, rig.Requests.PageNumber);

        Assert.True((await rig.Requests.PreviousPage()).Ok);
        Assert.Equal(2, rig.Requests.PageNumber);
    }

    [Fact]
    public async Task S4_2_Changing_a_filter_goes_back_to_the_first_page()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        await rig.Store.InsertImported(
            Enumerable.Range(0, 25).Select(i => new ImportedRequest("key" + i, 2 + i, car.Id, category.Id, "row" + i, Urgency.Medium, null, Start.AddMinutes(i))).ToList(),
            Start);
        await rig.Requests.Refresh();
        await rig.Requests.NextPage();
        Assert.Equal(2, rig.Requests.PageNumber);

        rig.Requests.Query = "row";
        await rig.Requests.Refresh();

        Assert.Equal(1, rig.Requests.PageNumber);
    }

    [Theory]
    [InlineData("\u0449\u0451\u0442\u043A\u0438", "wipers")]
    [InlineData("\u0429\u0401\u0422\u041A\u0418", "wipers")]
    [InlineData("cafe\u0301", "cafe-nfc")]
    [InlineData("CAF\u00C9", "cafe-nfc")]
    [InlineData("100%", "percent")]
    [InlineData("a_b", "underscore")]
    [InlineData("\u30D6\u30EC\u30FC\u30AD", "brake-ja")]
    [InlineData("  noise  ", "noise")]
    public async Task S4_3_Search_ignores_case_and_normalization_and_takes_special_characters_literally(string query, string expected)
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        await rig.Add(car, category, "\u0429\u0451\u0442\u043A\u0438 wipers");
        await rig.Add(car, category, "Caf\u00E9 cafe-nfc");
        await rig.Add(car, category, "Leak 100% percent");
        await rig.Add(car, category, "Leak a_b underscore");
        await rig.Add(car, category, "\u30D6\u30EC\u30FC\u30AD brake-ja");
        await rig.Add(car, category, "Engine noise");
        await rig.Add(car, category, "Leak 1005 other");

        rig.Requests.Query = query;
        var result = await rig.Requests.Refresh();

        Assert.True(result.Ok);
        var found = await rig.Store.GetRequest(rig.Requests.Items.Select(i => i.Id).First());
        Assert.Contains(expected, found!.Request.Description, StringComparison.Ordinal);
        Assert.Single(rig.Requests.Items);
    }

    [Fact]
    public async Task S4_3_Search_also_covers_the_vehicle_and_the_category_and_a_huge_query_does_not_fail()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car("T-17");
        var category = await rig.Cat("Suspension");
        await rig.Add(car, category, "something");

        rig.Requests.Query = "t-17";
        await rig.Requests.Refresh();
        Assert.Single(rig.Requests.Items);

        rig.Requests.Query = "SUSPENS";
        await rig.Requests.Refresh();
        Assert.Single(rig.Requests.Items);

        rig.Requests.Query = new string('x', 10_000);
        var result = await rig.Requests.Refresh();
        Assert.True(result.Ok);
        Assert.Empty(rig.Requests.Items);
    }

    [Fact]
    public async Task S4_4_The_card_shows_the_details_the_log_and_the_assignee_and_markup_stays_text()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat("Brakes");
        var id = await rig.Add(car, category, "<b>Leak</b> & {0} <script>", Urgency.High, new Instant(2026, 8, 1, 6, 30, 0, TimeSpan.Zero));
        await rig.Move(id, RequestStatus.Accepted);

        var result = await rig.Details.Load(id);

        Assert.True(result.Ok);
        var card = rig.Details;
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.RequestDetails_Title, ("id", id)), card.Title);
        Assert.Equal("31 | P31 | Make Model", card.VehicleText);
        Assert.Equal("Brakes", card.CategoryText);
        Assert.Equal(T(MessageKey.Urgency_High), card.UrgencyText);
        Assert.Equal("<b>Leak</b> & {0} <script>", card.Description);
        Assert.Equal("Root", card.AssigneeText);
        Assert.Equal(RequestStatus.Accepted, card.Status);
        Assert.Equal(2, card.History.Count);
        Assert.Equal(
            Translator.T(Locale.Ru, MessageKey.RequestDetails_HistoryFirst, ("time", Format.FormatInstant(new Instant(2026, 8, 1, 6, 30, 0, TimeSpan.Zero), TimeZoneInfo.FindSystemTimeZoneById(rig.State.Settings!.DisplayTimeZone))), ("to", T(MessageKey.Status_New))),
            card.History[0]);
        Assert.Contains(T(MessageKey.Status_Accepted), card.History[1], StringComparison.Ordinal);
        Assert.Contains(T(MessageKey.Status_New), card.History[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task S4_4_A_request_nobody_assigned_says_so_and_a_missing_request_shows_nothing()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());

        await rig.Details.Load(id);
        Assert.Equal(T(MessageKey.RequestDetails_NoAssignee), rig.Details.AssigneeText);
        Assert.True(rig.Details.HasDetails);

        var missing = await rig.Details.Load(999_999);

        Assert.False(missing.Ok);
        Assert.False(rig.Details.HasDetails);
        Assert.Equal(string.Empty, rig.Details.Title);
        Assert.Empty(rig.Details.History);
        Assert.Empty(rig.Details.Targets);
    }

    [Fact]
    public async Task S4_4_Opening_a_row_of_the_list_shows_its_card_and_no_row_changes_nothing()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Requests.Refresh();

        Assert.False((await rig.Requests.Open(null)).Ok);
        Assert.False(rig.Details.HasDetails);

        var result = await rig.Requests.Open(rig.Requests.Items.Single());

        Assert.True(result.Ok);
        Assert.True(rig.Details.HasDetails);
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.RequestDetails_Title, ("id", id)), rig.Details.Title);
    }

    [Theory]
    [InlineData(RequestStatus.NeedsRepair, ErrorCode.DiagnosisRequired)]
    [InlineData(RequestStatus.Checking, ErrorCode.WorkRequired)]
    [InlineData(RequestStatus.Rejected, ErrorCode.RejectReasonRequired)]
    public async Task S4_6_A_missing_required_text_is_refused_nothing_is_written_and_what_was_typed_stays(RequestStatus target, ErrorCode expected)
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        RequestStatus[] path = target switch
        {
            RequestStatus.NeedsRepair => ToDiagnosing,
            RequestStatus.Checking => [RequestStatus.Accepted, RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair],
            _ => [RequestStatus.Accepted],
        };
        await rig.Move(id, path);
        await rig.Details.Load(id);
        var before = (await rig.Store.GetRequest(id))!;
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == target);
        rig.Details.PartsNote = "typed parts";
        rig.Details.DiagnosisText = target == RequestStatus.NeedsRepair ? "   " : "typed diagnosis";

        var result = await rig.Details.ChangeStatus();

        Assert.Equal(expected, result.Error);
        Assert.Equal(Translator.T(Locale.Ru, Enum.Parse<MessageKey>("Error_" + expected)), rig.Details.ErrorText);
        var after = (await rig.Store.GetRequest(id))!;
        Assert.Equal(before.Request, after.Request);
        Assert.Equal(before.Changes.Count, after.Changes.Count);
        Assert.Equal("typed parts", rig.Details.PartsNote);
        Assert.Equal(target, rig.Details.SelectedTarget!.Status);
    }

    [Theory]
    [InlineData(RequestStatus.NeedsRepair, 2000, true)]
    [InlineData(RequestStatus.NeedsRepair, 2001, false)]
    [InlineData(RequestStatus.Checking, 2000, true)]
    [InlineData(RequestStatus.Checking, 2001, false)]
    [InlineData(RequestStatus.Rejected, 500, true)]
    [InlineData(RequestStatus.Rejected, 501, false)]
    [InlineData(RequestStatus.Accepted, 500, true)]
    [InlineData(RequestStatus.Accepted, 501, false)]
    public async Task S4_6_The_text_limits_pass_at_the_edge_and_fail_one_over(RequestStatus target, int length, bool passes)
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        RequestStatus[] path = target switch
        {
            RequestStatus.NeedsRepair => ToDiagnosing,
            RequestStatus.Checking => [RequestStatus.Accepted, RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair],
            RequestStatus.Rejected => [RequestStatus.Accepted],
            _ => [],
        };
        await rig.Move(id, path);
        await rig.Details.Load(id);
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == target);
        var text = new string('a', length);
        switch (target)
        {
            case RequestStatus.NeedsRepair:
                rig.Details.DiagnosisText = text;
                break;
            case RequestStatus.Checking:
                rig.Details.WorkDoneText = text;
                break;
            case RequestStatus.Rejected:
                rig.Details.RejectReason = text;
                break;
            default:
                rig.Details.PartsNote = text;
                break;
        }

        var result = await rig.Details.ChangeStatus();

        Assert.Equal(passes, result.Ok);
        Assert.Equal(passes ? target : path.LastOrDefault(RequestStatus.New), await rig.StatusOf(id));
        if (!passes)
        {
            var expected = target switch
            {
                RequestStatus.NeedsRepair => ErrorCode.DiagnosisTooLong,
                RequestStatus.Checking => ErrorCode.WorkTooLong,
                RequestStatus.Rejected => ErrorCode.RejectReasonTooLong,
                _ => ErrorCode.PartsTooLong,
            };
            Assert.Equal(expected, result.Error);
        }
    }

    [Fact]
    public async Task S4_8_The_same_target_again_changes_nothing_and_adds_no_log_row()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Details.Load(id);
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.Accepted);
        Assert.True((await rig.Details.ChangeStatus()).Ok);
        var once = (await rig.Store.GetRequest(id))!;

        // Another client already moved it there: the window still holds the old target.
        rig.Details.SelectedTarget = new StatusTarget(RequestStatus.Accepted, "x");
        var again = await rig.Details.ChangeStatus();

        Assert.True(again.Ok);
        Assert.Null(again.Error);
        var after = (await rig.Store.GetRequest(id))!;
        Assert.Equal(once.Request, after.Request);
        Assert.Equal(2, after.Changes.Count);
    }

    [Fact]
    public async Task S4_5_A_stale_window_gets_transition_not_allowed_and_shows_the_request_as_it_is_now()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Details.Load(id);
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.Accepted);
        rig.Details.PartsNote = "kept";
        await rig.Move(id, ToDiagnosing);

        var result = await rig.Details.ChangeStatus();

        Assert.Equal(ErrorCode.TransitionNotAllowed, result.Error);
        Assert.Equal(RequestStatus.Diagnosing, rig.Details.Status);
        Assert.Equal(RequestStatus.Diagnosing, await rig.StatusOf(id));
        Assert.Equal("kept", rig.Details.PartsNote);
        Assert.DoesNotContain(rig.Details.Targets, t => t.Status == RequestStatus.Accepted);
    }

    [Fact]
    public async Task S4_5_A_change_through_the_card_moves_the_request_clears_the_form_and_offers_the_next_statuses()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Details.Load(id);
        Assert.Equal(new[] { RequestStatus.Accepted, RequestStatus.Rejected }, rig.Details.Targets.Select(t => t.Status).ToArray());
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.Accepted);
        rig.Details.PartsNote = "typed";

        var result = await rig.Details.ChangeStatus();

        Assert.True(result.Ok);
        Assert.Equal(RequestStatus.Accepted, rig.Details.Status);
        Assert.Equal(string.Empty, rig.Details.PartsNote);
        Assert.Equal(new[] { RequestStatus.Diagnosing, RequestStatus.Rejected }, rig.Details.Targets.Select(t => t.Status).ToArray());
        Assert.Equal(2, rig.Details.History.Count);
    }

    [Fact]
    public async Task S4_10_Admin_sees_the_list_and_the_card_but_the_change_does_nothing()
    {
        await using var rig = await Rig.Create(Role.Admin);
        var id = await rig.Add(await rig.Car(), await rig.Cat());

        Assert.True((await rig.Requests.Refresh()).Ok);
        Assert.True((await rig.Details.Load(id)).Ok);
        Assert.False(rig.Details.CanChange);
        rig.Details.SelectedTarget = new StatusTarget(RequestStatus.Accepted, "x");

        var result = await rig.Details.ChangeStatus();

        Assert.False(result.Ok);
        Assert.Null(result.Error);
        Assert.Equal(RequestStatus.New, await rig.StatusOf(id));
    }

    [Fact]
    public async Task S4_10_The_mechanic_gets_the_form_while_the_request_can_move_and_not_after_it_is_closed()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Details.Load(id);
        Assert.True(rig.Details.CanChange);

        await rig.Move(id, ToClosed);
        await rig.Details.Load(id);

        Assert.False(rig.Details.CanChange);
        Assert.Empty(rig.Details.Targets);
        Assert.False((await rig.Details.ChangeStatus()).Ok);
    }

    [Fact]
    public async Task S4_11_A_safe_link_goes_to_the_launcher_and_the_button_shows_only_for_it()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat(), link: "https://drive.google.com/open?id=abc123");
        await rig.Details.Load(id);

        Assert.True(rig.Details.CanOpenAttachment);
        Assert.Equal(string.Empty, rig.Details.AttachmentText);
        var result = rig.Details.OpenAttachment();

        Assert.True(result.Ok);
        Assert.StartsWith("https://drive.google.com/open?id=abc123", Assert.Single(rig.Launcher.Opened), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/system32/calc.exe")]
    [InlineData("https://example.com/photo")]
    public async Task S4_11_A_link_that_is_not_safe_is_not_opened_and_is_shown_as_text(string link)
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat(), link: link);
        await rig.Details.Load(id);

        Assert.False(rig.Details.CanOpenAttachment);
        Assert.Equal(link, rig.Details.AttachmentText);
        var result = rig.Details.OpenAttachment();

        Assert.False(result.Ok);
        Assert.Empty(rig.Launcher.Opened);
    }

    [Fact]
    public async Task S4_11_A_request_without_a_link_shows_no_button_and_no_text()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Details.Load(id);

        Assert.False(rig.Details.CanOpenAttachment);
        Assert.Equal(string.Empty, rig.Details.AttachmentText);
        Assert.False(rig.Details.OpenAttachment().Ok);
        Assert.Empty(rig.Launcher.Opened);
    }

    [Fact]
    public async Task S4_12_An_empty_list_and_an_empty_filter_result_have_different_texts()
    {
        await using var rig = await Rig.Create();

        await rig.Requests.Refresh();
        var nothingAtAll = rig.Requests.EmptyText;

        await rig.Add(await rig.Car(), await rig.Cat());
        rig.Requests.Query = "no such text";
        await rig.Requests.Refresh();
        var nothingFound = rig.Requests.EmptyText;

        Assert.Equal(T(MessageKey.Requests_EmptyList), nothingAtAll);
        Assert.Equal(T(MessageKey.Requests_EmptyFilter), nothingFound);
        Assert.NotEqual(nothingAtAll, nothingFound);

        rig.Requests.Query = string.Empty;
        await rig.Requests.Refresh();
        Assert.Equal(string.Empty, rig.Requests.EmptyText);
    }

    [Fact]
    public async Task S4_12_A_status_filter_with_no_matches_says_nothing_was_found_not_that_the_list_is_empty()
    {
        await using var rig = await Rig.Create();
        await rig.Add(await rig.Car(), await rig.Cat());
        rig.Requests.StatusFilter = rig.Requests.StatusOptions.Single(o => o.Title == T(MessageKey.Status_Closed));

        await rig.Requests.Refresh();

        Assert.Equal(T(MessageKey.Requests_EmptyFilter), rig.Requests.EmptyText);
    }

    [Fact]
    public async Task S4_1_A_refresh_during_a_command_is_served_when_it_ends_and_a_user_without_rights_is_ignored()
    {
        await using var rig = await Rig.Create();
        await rig.Add(await rig.Car(), await rig.Cat());

        var first = rig.Requests.Refresh();
        var second = rig.Requests.Refresh();
        await first;
        await second;

        Assert.Single(rig.Requests.Items);
        var signedOut = new Session();
        var other = new RequestsViewModel(signedOut, rig.State, rig.Store, rig.Details);
        Assert.False((await other.Refresh()).Ok);
        Assert.Empty(other.Items);
    }

    [Fact]
    public async Task BUG_3_A_row_chosen_while_the_list_reloads_is_opened_when_the_reload_ends()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        await rig.Add(car, category, urgency: Urgency.High);
        var second = await rig.Add(car, category, urgency: Urgency.Low);
        await rig.Requests.Refresh();
        var chosen = rig.Requests.Items.Single(i => i.Id == second);

        // A reload that ends before the click is not the case under test, so the race is repeated until the click
        // lands while the reload still runs.
        var deferred = false;
        for (var attempt = 0; attempt < 50 && !deferred; attempt++)
        {
            var reload = rig.Requests.Refresh();
            var open = await rig.Requests.Open(chosen);
            await reload;
            deferred = !open.Ok;
            Assert.Equal(Translator.T(Locale.Ru, MessageKey.RequestDetails_Title, ("id", second)), rig.Details.Title);
        }

        Assert.True(deferred);
    }

    [Fact]
    public async Task BUG_3_A_request_asked_for_while_a_status_change_runs_is_shown_when_it_ends()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        var first = await rig.Add(car, category);
        var other = await rig.Add(car, category);
        await rig.Details.Load(first);
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.Accepted);

        var change = rig.Details.ChangeStatus();
        var load = await rig.Details.Load(other);
        await change;

        Assert.False(load.Ok);
        Assert.Equal(RequestStatus.Accepted, await rig.StatusOf(first));
        Assert.Equal(Translator.T(Locale.Ru, MessageKey.RequestDetails_Title, ("id", other)), rig.Details.Title);
        Assert.Equal(RequestStatus.New, rig.Details.Status);
    }

    [Fact]
    public async Task BUG_4_Every_refusal_is_shown_at_the_field_it_is_about_and_cleared_by_the_next_command()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Move(id, RequestStatus.Accepted, RequestStatus.Diagnosing);
        await rig.Details.Load(id);

        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.NeedsRepair);
        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_DiagnosisRequired), rig.Details.DiagnosisError);

        rig.Details.DiagnosisText = new string('a', 2001);
        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_DiagnosisTooLong), rig.Details.DiagnosisError);

        rig.Details.DiagnosisText = "ok";
        rig.Details.PartsNote = new string('b', 501);
        await rig.Details.ChangeStatus();
        Assert.Equal(string.Empty, rig.Details.DiagnosisError);
        Assert.Equal(T(MessageKey.Error_PartsTooLong), rig.Details.PartsNoteError);

        rig.Details.PartsNote = string.Empty;
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.Rejected);
        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_RejectReasonRequired), rig.Details.RejectReasonError);
        Assert.Equal(string.Empty, rig.Details.PartsNoteError);

        rig.Details.RejectReason = new string('c', 501);
        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_RejectReasonTooLong), rig.Details.RejectReasonError);
    }

    [Fact]
    public async Task BUG_4_The_work_text_and_a_refused_transition_have_their_own_fields()
    {
        await using var rig = await Rig.Create();
        var id = await rig.Add(await rig.Car(), await rig.Cat());
        await rig.Move(id, RequestStatus.Accepted, RequestStatus.Diagnosing, RequestStatus.NeedsRepair, RequestStatus.InRepair);
        await rig.Details.Load(id);
        rig.Details.SelectedTarget = rig.Details.Targets.Single(t => t.Status == RequestStatus.Checking);

        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_WorkRequired), rig.Details.WorkDoneError);

        rig.Details.WorkDoneText = new string('w', 2001);
        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_WorkTooLong), rig.Details.WorkDoneError);

        rig.Details.WorkDoneText = "done";
        await rig.Move(id, RequestStatus.Checking);
        rig.Details.SelectedTarget = new StatusTarget(RequestStatus.Accepted, "x");
        await rig.Details.ChangeStatus();
        Assert.Equal(T(MessageKey.Error_TransitionNotAllowed), rig.Details.TargetError);
        Assert.Equal(string.Empty, rig.Details.WorkDoneError);
    }

    [Fact]
    public async Task S4_2_The_database_page_and_the_text_search_page_give_the_same_order()
    {
        await using var rig = await Rig.Create();
        var car = await rig.Car();
        var category = await rig.Cat();
        var urgencies = new[] { Urgency.Low, Urgency.High, Urgency.Medium };
        var rows = Enumerable.Range(0, 45)
            .Select(i => new ImportedRequest("key" + i, 2 + i, car.Id, category.Id, "row" + i, urgencies[i % 3], null, Start.AddMinutes(i % 7)))
            .ToList();
        await rig.Store.InsertImported(rows, Start);

        for (var page = 1; page <= 3; page++)
        {
            var filter = new RequestFilter(null, true, null, null, null, page);
            var byDatabase = await rig.Store.ListRequests(filter);
            var byText = await rig.Store.ListRequests(filter with { Query = "row" });

            Assert.Equal(byDatabase.Items.Select(r => r.Id), byText.Items.Select(r => r.Id));
            Assert.Equal((byDatabase.PageNumber, byDatabase.PageCount, byDatabase.Total), (byText.PageNumber, byText.PageCount, byText.Total));
        }

        var beyond = await rig.Store.ListRequests(new RequestFilter(null, true, null, null, null, 99));
        Assert.Equal(3, beyond.PageNumber);
        Assert.Equal(5, beyond.Items.Count);
    }
}
