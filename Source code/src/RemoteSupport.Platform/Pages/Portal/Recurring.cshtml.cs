using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RemoteSupport.Platform.Data;
using RemoteSupport.Platform.Services;

namespace RemoteSupport.Platform.Pages.Portal;

/// <summary>
/// Every recurring task this person may see (2026-10-07): the active ones by when they are next
/// due, then the cancelled ones. Whoever sees every ticket sees them all; a technician sees the
/// ones they are on.
/// </summary>
public sealed class RecurringModel : PortalPage
{
    private readonly RecurringTaskService _rec;
    private readonly ClientService _clients;
    private readonly IDbContextFactory<PlatformDb> _dbf;
    public RecurringModel(TenantService t, RecurringTaskService rec, ClientService clients, IDbContextFactory<PlatformDb> dbf) : base(t)
    { _rec = rec; _clients = clients; _dbf = dbf; }

    public List<RecurringRow> Rows { get; private set; } = new();
    public List<string> Kinds { get; private set; } = new();
    public List<string> Everyone { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync(string? done, int? n)
    {
        if (!await LoadAsync()) return Redirect("/login");
        Rows = await _rec.ListAsync(TenantId, MyRole, Me);
        Kinds = await _rec.KindsAsync(TenantId);
        await using var db = await _dbf.CreateDbContextAsync();
        Everyone = await db.Technicians.Where(t => t.TenantId == TenantId && !t.Disabled && t.Role != 0)
            .OrderBy(t => t.DisplayName).Select(t => t.DisplayName).ToListAsync();
        // The address carries a code and the task's number, never words (§105) nor its id (§159); the words are the row's.
        var row = Rows.FirstOrDefault(x => x.Task.Number == n)?.Task;
        if (row != null)
            Message = done switch
            {
                "set" => $"\"{row.Title}\" is set up. " + (row.LastOpenedFor != null
                    ? "Today's ticket is open."
                    : $"The first one opens on the morning of {RecurringTaskService.Day(row.NextDue)}."),
                "changed" => $"\"{row.Title}\" is changed. Next: {RecurringTaskService.Day(row.NextDue)}.",
                "cancelled" => $"\"{row.Title}\" is cancelled. No more will be opened.",
                _ => ""
            };
        return Page();
    }

    public async Task<IActionResult> OnGetTaskAsync(int id)
    {
        if (!await LoadAsync()) return Unauthorized();
        var r = await _rec.GetAsync(TenantId, id);
        if (r == null || !RecurringTaskService.MaySee(r, MyRole, Me)) return NotFound();
        var client = r.ClientId.HasValue ? await _clients.GetAsync(TenantId, r.ClientId.Value) : null;
        bool may = r.CancelledUtc == null && RecurringTaskService.MayChange(r, MyRole, Me);
        return new JsonResult(new
        {
            id = r.Id,
            number = r.Number,
            title = r.Title,
            details = r.Details,
            kind = r.Kind,
            priority = (int)r.Priority,
            priorityName = RemoteSupport.Shared.TicketSummary.PriorityNames[(int)r.Priority],
            clientId = r.ClientId ?? 0,
            clientName = client?.Name ?? "",
            assignedTo = r.AssignedTo,
            people = Assignees.Parse(r.AssignedTo),
            repeats = (int)r.Repeats,
            repeatsText = RecurringTaskService.Describe(r),
            weekdaysOnly = r.WeekdaysOnly,
            days = r.Days,
            monthDay = r.MonthDay,
            nextDue = r.CancelledUtc != null ? "Cancelled" : RecurringTaskService.Day(r.NextDue),
            cancelled = r.CancelledUtc != null,
            mayChange = may,
            editUrl = PortalAddresses.Recurring(r.Number)
        });
    }
}
