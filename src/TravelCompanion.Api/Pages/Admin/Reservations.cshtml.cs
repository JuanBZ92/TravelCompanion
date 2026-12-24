using TravelCompanion.Api.Services;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;

namespace TravelCompanion.Api.Pages.Admin;

public sealed class ReservationsModel(
    TravelCompanionDbContext dbContext,
    IPasswordHasher<Trip>? tripPinHasher = null,
    IPlaceSource? placeSource = null) : PageModel
{
    private const int DefaultPageSize = 50;
    private const int MaximumPageSize = 100;
    public List<TripRow> Trips { get; private set; } = [];
    public List<ReservationRow> Reservations { get; private set; } = [];
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public int PageSize { get; set; } = DefaultPageSize;
    public int TotalReservations { get; private set; }
    public int TotalReservationPages => Math.Max(1, (int)Math.Ceiling(TotalReservations / (double)PageSize));
    public List<SelectListItem> TripOptions { get; private set; } = [];
    public List<SelectListItem> UserOptions { get; private set; } = [];
    public List<SelectListItem> DestinationOptions { get; private set; } = [];
    public List<SelectListItem> RecommendationOptions { get; private set; } = [];
    public List<SelectListItem> TypeOptions { get; } =
    [
        new("Evento", ReservationType.Event.ToString()),
        new("Vuelo", ReservationType.Flight.ToString()),
        new("Hospedaje", ReservationType.Lodging.ToString())
    ];
    public List<SelectListItem> PlanningKindOptions { get; } =
    [
        new("Evento manual", ScheduleItemKind.ManualEvent.ToString()),
        new("Reserva confirmada", ScheduleItemKind.ConfirmedReservation.ToString()),
        new("Recomendacion asignada", ScheduleItemKind.Recommendation.ToString())
    ];
    [TempData]
    public string? StatusMessage { get; set; }

    // Keep reservation errors under Input even when only the trip form was posted.
    [BindProperty(Name = nameof(Input))]
    public ReservationInput Input { get; set; } = new();

    [BindProperty]
    public TripForm TripInput { get; set; } = new();

    public Guid? SelectedTripId { get; private set; }

    public async Task OnGetAsync(Guid? selectedTripId, Guid? editId, Guid? editTripId)
    {
        SelectedTripId = selectedTripId;
        await LoadPageDataAsync(selectedTripId);

        if (editTripId.HasValue)
        {
            var trip = await dbContext.Trips.FindAsync(editTripId.Value);
            if (trip is not null)
            {
                TripInput = TripForm.FromEntity(trip);
                SelectedTripId = trip.Id;
            }
        }
        else
        {
            SetDefaultTripFormValues();
        }

        if (editId.HasValue)
        {
            var reservation = await dbContext.Reservations.FindAsync(editId.Value);
            if (reservation is not null)
            {
                Input = ReservationInput.FromEntity(reservation);
                SelectedTripId = reservation.TripId;
            }
        }
        else
        {
            SetDefaultReservationFormValues();
        }
    }

    public async Task<IActionResult> OnPostSaveTripAsync()
    {
        RemoveModelStateForPrefix(nameof(Input));

        Trip? trip = null;
        if (TripInput.Id is { } tripId)
        {
            trip = await dbContext.Trips.FindAsync(tripId);
            if (trip is null) return NotFound();
            if (trip.AppUserId != TripInput.UserId)
            {
                // Discard the whole attempted transfer, including any replacement PIN.
                RemoveModelStateForPrefix(nameof(TripInput));
                TripInput = TripForm.FromEntity(trip);
                ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.UserId)}",
                    "No se puede cambiar el titular de un viaje desde esta pantalla.");
            }
        }

        if (TripInput.UserId == Guid.Empty)
        {
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.UserId)}", "Selecciona un usuario.");
        }

        if (TripInput.DestinationId == Guid.Empty)
        {
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.DestinationId)}", "Selecciona un destino.");
        }

        await ApplyTravelerNameDefaultAsync();

        if (string.IsNullOrWhiteSpace(TripInput.TravelerName))
        {
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.TravelerName)}", "El nombre del viajero es obligatorio.");
        }

        if (TripInput.EndsOn < TripInput.StartsOn)
        {
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.EndsOn)}", "La fecha final no puede ser anterior al inicio.");
        }

        var normalizedPin = TripInput.AccessPin ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(normalizedPin)
            && (normalizedPin.Length != 6 || normalizedPin.Any(character => !char.IsDigit(character))))
        {
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.AccessPin)}", "El PIN debe tener exactamente 6 numeros.");
        }
        else if (normalizedPin == TravelCompanion.Api.Options.FreePreviewOptions.ReservedPin)
        {
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.AccessPin)}", "El PIN 0000 esta reservado para el mapa gratuito.");
        }

        else if (!string.IsNullOrWhiteSpace(normalizedPin)
            && !await TravelCompanion.Api.Services.AccessPinAvailability.IsAvailableAsync(dbContext, normalizedPin, TripInput.Id))
            ModelState.AddModelError($"{nameof(TripInput)}.{nameof(TripInput.AccessPin)}", "El PIN ya pertenece a otro acceso o borrador.");

        await ApplyTripTimeZoneDefaultAsync();

        if (!ModelState.IsValid)
        {
            SelectedTripId = TripInput.Id;
            await LoadPageDataAsync(SelectedTripId);
            SetDefaultReservationFormValues();
            return Page();
        }

        if (trip is null)
        {
            trip = new Trip
            {
                Id = Guid.NewGuid(),
                AppUserId = TripInput.UserId,
                DestinationId = TripInput.DestinationId,
                TravelerName = string.Empty
            };
            dbContext.Trips.Add(trip);
        }

        TripInput.ApplyTo(trip, tripPinHasher ?? new PasswordHasher<Trip>(), normalizedPin);
        MarkPublishedPlanChanged(trip);
        await dbContext.SaveChangesAsync();
        return RedirectToReservations(trip.Id);
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        RemoveModelStateForPrefix(nameof(TripInput));

        if (Input.TripId == Guid.Empty)
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.TripId)}", "Selecciona un viaje.");
        }

        await ApplyRecommendationDefaultsAsync();
        ApplyPlanningKindDefaults();

        if (Input.PlanningKind == ScheduleItemKind.Recommendation && !Input.RecommendationId.HasValue)
        {
            ModelState.AddModelError(
                $"{nameof(Input)}.{nameof(Input.RecommendationId)}",
                "Una recomendacion asignada debe estar vinculada a una recomendacion existente.");
        }

        if (string.IsNullOrWhiteSpace(Input.Title))
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.Title)}", "El titulo es obligatorio.");
        }

        if (string.IsNullOrWhiteSpace(Input.City))
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.City)}", "La ciudad es obligatoria.");
        }

        if (Input.Type is not ReservationType.Flight && string.IsNullOrWhiteSpace(Input.LocationName))
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.LocationName)}", "El lugar es obligatorio.");
        }

        if (Input.Type == ReservationType.Flight)
        {
            if (string.IsNullOrWhiteSpace(Input.FlightNumber))
            {
                ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.FlightNumber)}", "El numero de vuelo es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(Input.OriginName))
            {
                ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.OriginName)}", "El origen es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(Input.DestinationName))
            {
                ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.DestinationName)}", "El destino es obligatorio.");
            }
        }

        if (Input.Type == ReservationType.Lodging && Input.EndsOn is null)
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.EndsOn)}", "La fecha de salida es obligatoria para hospedajes.");
        }

        if (!ModelState.IsValid)
        {
            SelectedTripId = Input.TripId;
            await LoadPageDataAsync(SelectedTripId);
            SetDefaultTripFormValues();
            return Page();
        }

        Reservation reservation;
        if (Input.Id.HasValue)
        {
            reservation = await dbContext.Reservations.FindAsync(Input.Id.Value)
                ?? throw new InvalidOperationException("Reservation not found.");
        }
        else
        {
            reservation = new Reservation
            {
                Id = Guid.NewGuid(),
                TripId = Input.TripId,
                Type = Input.Type,
                PlanningKind = Input.PlanningKind,
                Title = string.Empty,
                City = string.Empty,
                LocationName = string.Empty,
                Address = string.Empty,
                ConfirmationCode = string.Empty,
                Notes = string.Empty
            };
            dbContext.Reservations.Add(reservation);
        }

        var previousPlace = reservation.RecommendationId;
        Input.ApplyTo(reservation);
        if (previousPlace != Input.RecommendationId) reservation.CapturePlace(selectedPlace);
        var reservationTrip = await dbContext.Trips.FindAsync(reservation.TripId);
        if (reservationTrip is not null)
        {
            MarkPublishedPlanChanged(reservationTrip);
        }
        await dbContext.SaveChangesAsync();
        return RedirectToReservations(reservation.TripId);
    }

    public async Task<IActionResult> OnPostDeleteTripAsync(Guid id)
    {
        var trip = await dbContext.Trips
            .Include(existingTrip => existingTrip.Reservations)
            .FirstOrDefaultAsync(existingTrip => existingTrip.Id == id);

        if (trip is null)
        {
            return RedirectToPage();
        }

        if (trip.Reservations.Count > 0)
        {
            StatusMessage = "No se puede borrar un viaje con elementos de agenda. Borralos primero.";
            return RedirectToPage(new { selectedTripId = id });
        }

        dbContext.Trips.Remove(trip);
        await dbContext.SaveChangesAsync();
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id, Guid? selectedTripId)
    {
        var reservation = await dbContext.Reservations.FindAsync(id);
        if (reservation is not null)
        {
            selectedTripId = reservation.TripId;
            dbContext.Reservations.Remove(reservation);
            var trip = await dbContext.Trips.FindAsync(reservation.TripId);
            if (trip is not null)
            {
                MarkPublishedPlanChanged(trip);
            }
            await dbContext.SaveChangesAsync();
        }

        return selectedTripId.HasValue
            ? RedirectToReservations(selectedTripId.Value)
            : RedirectToPage();
    }

    private RedirectToPageResult RedirectToReservations(Guid selectedTripId)
    {
        return RedirectToPage(null, null, new { selectedTripId }, "reservations-list");
    }

    private async Task LoadPageDataAsync(Guid? selectedTripId)
    {
        PageSize = Math.Clamp(PageSize, 1, MaximumPageSize);
        var requestAborted = HttpContext?.RequestAborted ?? CancellationToken.None;
        UserOptions = await dbContext.AppUsers
            .AsNoTracking()
            .OrderBy(user => user.Email)
            .Select(user => new SelectListItem($"{user.DisplayName} ({user.Email})", user.Id.ToString()))
            .ToListAsync();

        DestinationOptions = await dbContext.Destinations
            .AsNoTracking()
            .OrderBy(destination => destination.Name)
            .Select(destination => new SelectListItem(destination.Name, destination.Id.ToString()))
            .ToListAsync();

        RecommendationOptions = (await PlaceCatalog.ReadAsync(dbContext, placeSource, HttpContext?.RequestAborted ?? default)).Places
            .OrderBy(recommendation => recommendation.Destination != null ? recommendation.Destination.Name : string.Empty)
            .ThenBy(recommendation => recommendation.Title)
            .Select(recommendation => new SelectListItem(
                $"{recommendation.Title} - {recommendation.Category} ({(recommendation.Destination != null ? recommendation.Destination.Name : "Unknown")})",
                recommendation.Id.ToString()))
            .ToList();
        RecommendationOptions.Insert(0, new SelectListItem("Sin recomendacion vinculada", string.Empty));

        TripOptions = await dbContext.Trips
            .AsNoTracking()
            .Include(trip => trip.Destination)
            .Include(trip => trip.AppUser)
            .OrderByDescending(trip => trip.StartsOn)
            .Select(trip => new SelectListItem(
                $"{trip.TravelerName} - {(trip.Destination != null ? trip.Destination.Name : "Unknown")} ({trip.StartsOn:yyyy-MM-dd})",
                trip.Id.ToString()))
            .ToListAsync();

        Trips = await dbContext.Trips
            .AsNoTracking()
            .Include(trip => trip.Destination)
            .Include(trip => trip.AppUser)
            .Include(trip => trip.Reservations)
            .OrderByDescending(trip => trip.StartsOn)
            .Select(trip => new TripRow(
                trip.Id,
                trip.ExternalId,
                trip.AppUser != null ? trip.AppUser.Email : "-",
                trip.TravelerName,
                trip.Destination != null ? trip.Destination.Name : "Unknown",
                trip.StartsOn,
                trip.EndsOn,
                trip.TimeZoneId,
                !string.IsNullOrWhiteSpace(trip.AccessPinHash),
                trip.Reservations.Count))
            .ToListAsync();

        var reservationsQuery = dbContext.Reservations
            .AsNoTracking()
            .Include(reservation => reservation.Trip)
                .ThenInclude(trip => trip!.Destination)
            .Include(reservation => reservation.Trip)
                .ThenInclude(trip => trip!.AppUser)
            .AsQueryable();

        if (selectedTripId.HasValue)
        {
            reservationsQuery = reservationsQuery.Where(reservation => reservation.TripId == selectedTripId.Value);
        }

        TotalReservations = await reservationsQuery.CountAsync(requestAborted);
        PageNumber = Math.Clamp(PageNumber, 1, TotalReservationPages);
        Reservations = await reservationsQuery
            .OrderBy(reservation => reservation.Date)
            .ThenBy(reservation => reservation.StartsAt)
            .ThenBy(reservation => reservation.Id)
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .Select(reservation => new ReservationRow(
                reservation.Id,
                reservation.ExternalId,
                reservation.Trip != null
                    ? $"{reservation.Trip.TravelerName} - {(reservation.Trip.Destination != null ? reservation.Trip.Destination.Name : "Unknown")}"
                    : "Unknown",
                reservation.Date,
                reservation.StartsAt,
                reservation.EndsOn,
                reservation.EndsAt,
                reservation.TimeZoneId,
                reservation.Type,
                reservation.PlanningKind,
                reservation.Title,
                reservation.City,
                reservation.LocationName,
                reservation.Address,
                reservation.ConfirmationCode,
                reservation.Airline,
                reservation.FlightNumber,
                reservation.OriginName,
                reservation.DestinationName,
                reservation.OriginAirport,
                reservation.DestinationAirport,
                reservation.SourceName,
                reservation.RecommendationId.HasValue ? reservation.Title : null))
            .ToListAsync(requestAborted);
    }

    private static void MarkPublishedPlanChanged(Trip trip)
    {
        var now = DateTimeOffset.UtcNow;
        trip.PublicationStatus = TripPublicationStatus.Published;
        trip.PublishedAtUtc ??= now;
        trip.UpdatedAtUtc = now;
        trip.PlanRevision++;
    }

    private void SetDefaultTripFormValues()
    {
        if (TripInput.UserId == Guid.Empty && UserOptions.Count > 0)
        {
            TripInput.UserId = Guid.Parse(UserOptions[0].Value);
        }

        if (string.IsNullOrWhiteSpace(TripInput.TravelerName))
        {
            TripInput.TravelerName = GetDisplayNameFromUserOption(TripInput.UserId);
        }

        if (TripInput.DestinationId == Guid.Empty && DestinationOptions.Count > 0)
        {
            TripInput.DestinationId = Guid.Parse(DestinationOptions[0].Value);
        }

        if (TripInput.StartsOn == default)
        {
            TripInput.StartsOn = DateOnly.FromDateTime(DateTime.Today);
        }

        if (TripInput.EndsOn == default)
        {
            TripInput.EndsOn = TripInput.StartsOn.AddDays(7);
        }

        if (string.IsNullOrWhiteSpace(TripInput.TimeZoneId))
        {
            TripInput.TimeZoneId = "UTC";
        }
    }

    private void SetDefaultReservationFormValues()
    {
        if (Input.TripId == Guid.Empty)
        {
            if (SelectedTripId.HasValue)
            {
                Input.TripId = SelectedTripId.Value;
            }
            else if (TripOptions.Count > 0)
            {
                Input.TripId = Guid.Parse(TripOptions[0].Value);
            }
        }

        if (Input.Date == default)
        {
            Input.Date = DateOnly.FromDateTime(DateTime.Today);
        }

        if (Input.StartsAt == default)
        {
            Input.StartsAt = new TimeOnly(9, 0);
        }
    }

    private void RemoveModelStateForPrefix(string prefix)
    {
        foreach (var key in ModelState.Keys
            .Where(key => string.Equals(key, prefix, StringComparison.Ordinal) ||
                key.StartsWith($"{prefix}.", StringComparison.Ordinal))
            .ToList())
        {
            ModelState.Remove(key);
        }
    }

    private async Task ApplyTravelerNameDefaultAsync()
    {
        if (TripInput.UserId == Guid.Empty || !string.IsNullOrWhiteSpace(TripInput.TravelerName))
        {
            return;
        }

        var user = await dbContext.AppUsers
            .AsNoTracking()
            .Where(existingUser => existingUser.Id == TripInput.UserId)
            .Select(existingUser => new { existingUser.DisplayName, existingUser.Email })
            .FirstOrDefaultAsync();

        if (user is null)
        {
            return;
        }

        TripInput.TravelerName = string.IsNullOrWhiteSpace(user.DisplayName)
            ? user.Email
            : user.DisplayName.Trim();

        ModelState.Remove($"{nameof(TripInput)}.{nameof(TripInput.TravelerName)}");
    }

    private async Task ApplyTripTimeZoneDefaultAsync()
    {
        if (TripInput.DestinationId == Guid.Empty || !string.IsNullOrWhiteSpace(TripInput.TimeZoneId))
        {
            return;
        }

        var destinationTimeZoneId = await dbContext.Destinations
            .AsNoTracking()
            .Where(destination => destination.Id == TripInput.DestinationId)
            .Select(destination => destination.TimeZoneId)
            .FirstOrDefaultAsync();

        TripInput.TimeZoneId = string.IsNullOrWhiteSpace(destinationTimeZoneId)
            ? "UTC"
            : destinationTimeZoneId.Trim();

        ModelState.Remove($"{nameof(TripInput)}.{nameof(TripInput.TimeZoneId)}");
    }

    private async Task ApplyRecommendationDefaultsAsync()
    {
        if (!Input.RecommendationId.HasValue)
        {
            return;
        }

        var recommendation = (await PlaceCatalog.ReadAsync(dbContext, placeSource, HttpContext?.RequestAborted ?? default))
            .Places.FirstOrDefault(existing => existing.Id == Input.RecommendationId.Value);
        if (recommendation is null)
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.RecommendationId)}", "Selecciona una recomendacion valida.");
            return;
        }

        var tripDestinationId = await dbContext.Trips
            .AsNoTracking()
            .Where(trip => trip.Id == Input.TripId)
            .Select(trip => (Guid?)trip.DestinationId)
            .FirstOrDefaultAsync();
        if (tripDestinationId.HasValue && tripDestinationId.Value != recommendation.DestinationId)
        {
            ModelState.AddModelError($"{nameof(Input)}.{nameof(Input.RecommendationId)}", "La recomendacion debe pertenecer al destino del viaje.");
            return;
        }

        selectedPlace = recommendation;
        Input.Type = ReservationType.Event;
        if (string.IsNullOrWhiteSpace(Input.Title))
        {
            Input.Title = recommendation.Title;
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.Title)}");
        }

        if (string.IsNullOrWhiteSpace(Input.City))
        {
            Input.City = ResolveCity(recommendation);
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.City)}");
        }

        if (string.IsNullOrWhiteSpace(Input.LocationName))
        {
            Input.LocationName = recommendation.Title;
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.LocationName)}");
        }

        if (string.IsNullOrWhiteSpace(Input.Address))
        {
            Input.Address = recommendation.Neighborhood;
        }

        if (!Input.EndsAt.HasValue && recommendation.SuggestedDurationMinutes > 0)
        {
            Input.EndsAt = Input.StartsAt.AddMinutes(recommendation.SuggestedDurationMinutes);
        }

        if (string.IsNullOrWhiteSpace(Input.SourceName))
        {
            Input.SourceName = recommendation.SourceName;
        }

        if (string.IsNullOrWhiteSpace(Input.SourceUrl))
        {
            Input.SourceUrl = recommendation.SourceUrl;
        }
    }

    private Recommendation? selectedPlace;

    private void ApplyPlanningKindDefaults()
    {
        if (Input.Type is ReservationType.Flight or ReservationType.Lodging)
        {
            Input.PlanningKind = ScheduleItemKind.ConfirmedReservation;
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.PlanningKind)}");
            return;
        }

        if (Input.RecommendationId.HasValue && Input.PlanningKind == ScheduleItemKind.ManualEvent)
        {
            Input.PlanningKind = ScheduleItemKind.Recommendation;
            ModelState.Remove($"{nameof(Input)}.{nameof(Input.PlanningKind)}");
        }
    }

    private string GetDisplayNameFromUserOption(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            return string.Empty;
        }

        var option = UserOptions.FirstOrDefault(userOption => userOption.Value == userId.ToString());
        if (option is null)
        {
            return string.Empty;
        }

        var parenthesisIndex = option.Text.IndexOf(" (", StringComparison.Ordinal);
        return parenthesisIndex > 0
            ? option.Text[..parenthesisIndex].Trim()
            : option.Text.Trim();
    }

    private static string NormalizePin(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Trim();
    }

    private static string ResolveCity(Recommendation recommendation)
    {
        var parts = recommendation.Neighborhood
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.FirstOrDefault(part => !string.IsNullOrWhiteSpace(part))
            ?? recommendation.Destination?.Name
            ?? "Destino";
    }

    public sealed record TripRow(
        Guid Id,
        string? ExternalId,
        string UserEmail,
        string TravelerName,
        string DestinationName,
        DateOnly StartsOn,
        DateOnly EndsOn,
        string TimeZoneId,
        bool HasAccessPin,
        int ReservationCount);

    public sealed record ReservationRow(
        Guid Id,
        string? ExternalId,
        string TripName,
        DateOnly Date,
        TimeOnly StartsAt,
        DateOnly? EndsOn,
        TimeOnly? EndsAt,
        string? TimeZoneId,
        ReservationType Type,
        ScheduleItemKind PlanningKind,
        string Title,
        string City,
        string LocationName,
        string Address,
        string ConfirmationCode,
        string? Airline,
        string? FlightNumber,
        string? OriginName,
        string? DestinationName,
        string? OriginAirport,
        string? DestinationAirport,
        string? SourceName,
        string? RecommendationTitle)
    {
        public string TypeLabel => Type switch
        {
            ReservationType.Flight => "Vuelo",
            ReservationType.Lodging => "Hospedaje",
            _ => "Evento"
        };

        public string PlanningKindLabel => PlanningKind switch
        {
            ScheduleItemKind.ConfirmedReservation => "Reserva confirmada",
            ScheduleItemKind.TravelerReservation => "Reserva del viajero",
            ScheduleItemKind.Recommendation => "Recomendacion",
            _ => "Evento manual"
        };

        public string PlaceLabel => Type == ReservationType.Flight
            ? $"{OriginName} -> {DestinationName}"
            : LocationName;

        public bool HasRecommendation => !string.IsNullOrWhiteSpace(RecommendationTitle);
    }

    public sealed class ReservationInput
    {
        public Guid? Id { get; set; }

        [StringLength(160, ErrorMessage = "El external id no puede superar 160 caracteres.")]
        public string? ExternalId { get; set; }

        [Required(ErrorMessage = "Selecciona un viaje.")]
        public Guid TripId { get; set; }

        public Guid? RecommendationId { get; set; }

        [Required(ErrorMessage = "Selecciona un tipo.")]
        public ReservationType Type { get; set; } = ReservationType.Event;

        [Required(ErrorMessage = "Selecciona la naturaleza del elemento.")]
        public ScheduleItemKind PlanningKind { get; set; } = ScheduleItemKind.ManualEvent;

        [Required(ErrorMessage = "La fecha es obligatoria.")]
        public DateOnly Date { get; set; }

        [Required(ErrorMessage = "El horario de inicio es obligatorio.")]
        public TimeOnly StartsAt { get; set; }

        public DateOnly? EndsOn { get; set; }
        public TimeOnly? EndsAt { get; set; }

        [StringLength(120, ErrorMessage = "La zona horaria no puede superar 120 caracteres.")]
        public string? TimeZoneId { get; set; }

        [Required(ErrorMessage = "El titulo es obligatorio.")]
        [StringLength(160, ErrorMessage = "El titulo no puede superar 160 caracteres.")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "La ciudad es obligatoria.")]
        [StringLength(120, ErrorMessage = "La ciudad no puede superar 120 caracteres.")]
        public string City { get; set; } = string.Empty;

        [StringLength(180, ErrorMessage = "El lugar no puede superar 180 caracteres.")]
        public string? LocationName { get; set; }

        [StringLength(240, ErrorMessage = "La direccion no puede superar 240 caracteres.")]
        public string? Address { get; set; }

        [StringLength(80, ErrorMessage = "El codigo no puede superar 80 caracteres.")]
        public string? ConfirmationCode { get; set; }

        [StringLength(1000, ErrorMessage = "Las notas no pueden superar 1000 caracteres.")]
        public string? Notes { get; set; }

        [StringLength(120, ErrorMessage = "La aerolinea no puede superar 120 caracteres.")]
        public string? Airline { get; set; }

        [StringLength(40, ErrorMessage = "El numero de vuelo no puede superar 40 caracteres.")]
        public string? FlightNumber { get; set; }

        [StringLength(120, ErrorMessage = "El origen no puede superar 120 caracteres.")]
        public string? OriginName { get; set; }

        [StringLength(120, ErrorMessage = "El destino no puede superar 120 caracteres.")]
        public string? DestinationName { get; set; }

        [StringLength(80, ErrorMessage = "El aeropuerto de origen no puede superar 80 caracteres.")]
        public string? OriginAirport { get; set; }

        [StringLength(80, ErrorMessage = "El aeropuerto de destino no puede superar 80 caracteres.")]
        public string? DestinationAirport { get; set; }

        [StringLength(160, ErrorMessage = "La fuente no puede superar 160 caracteres.")]
        public string? SourceName { get; set; }

        [StringLength(512, ErrorMessage = "La URL fuente no puede superar 512 caracteres.")]
        public string? SourceUrl { get; set; }

        public static ReservationInput FromEntity(Reservation reservation)
        {
            return new ReservationInput
            {
                Id = reservation.Id,
                ExternalId = reservation.ExternalId,
                TripId = reservation.TripId,
                RecommendationId = reservation.RecommendationId,
                Type = reservation.Type,
                PlanningKind = reservation.PlanningKind == ScheduleItemKind.TravelerReservation
                    ? ScheduleItemKind.ConfirmedReservation : reservation.PlanningKind,
                Date = reservation.Date,
                StartsAt = reservation.StartsAt,
                EndsOn = reservation.EndsOn,
                EndsAt = reservation.EndsAt,
                TimeZoneId = reservation.TimeZoneId,
                Title = reservation.Title,
                City = reservation.City,
                LocationName = reservation.LocationName,
                Address = reservation.Address,
                ConfirmationCode = reservation.ConfirmationCode,
                Notes = reservation.Notes,
                Airline = reservation.Airline,
                FlightNumber = reservation.FlightNumber,
                OriginName = reservation.OriginName,
                DestinationName = reservation.DestinationName,
                OriginAirport = reservation.OriginAirport,
                DestinationAirport = reservation.DestinationAirport,
                SourceName = reservation.SourceName,
                SourceUrl = reservation.SourceUrl
            };
        }

        public void ApplyTo(Reservation reservation)
        {
            reservation.ExternalId = NormalizeOptional(ExternalId);
            reservation.TripId = TripId;
            reservation.RecommendationId = RecommendationId;
            reservation.Type = Type;
            // The form shows confirmed bookings together; only the traveler editor can mark one as personal.
            if (reservation.PlanningKind != ScheduleItemKind.TravelerReservation
                || PlanningKind != ScheduleItemKind.ConfirmedReservation || Type != ReservationType.Event)
                reservation.PlanningKind = PlanningKind;
            reservation.Date = Date;
            reservation.StartsAt = StartsAt;
            reservation.EndsOn = EndsOn;
            reservation.EndsAt = EndsAt;
            reservation.TimeZoneId = NormalizeOptional(TimeZoneId);
            reservation.Title = Title.Trim();
            reservation.City = City.Trim();
            reservation.LocationName = NormalizeRequiredText(LocationName);
            reservation.Address = NormalizeRequiredText(Address);
            reservation.ConfirmationCode = NormalizeRequiredText(ConfirmationCode);
            reservation.Notes = NormalizeRequiredText(Notes);
            reservation.Airline = NormalizeOptional(Airline);
            reservation.FlightNumber = NormalizeOptional(FlightNumber);
            reservation.OriginName = NormalizeOptional(OriginName);
            reservation.DestinationName = NormalizeOptional(DestinationName);
            reservation.OriginAirport = NormalizeOptional(OriginAirport);
            reservation.DestinationAirport = NormalizeOptional(DestinationAirport);
            reservation.SourceName = NormalizeOptional(SourceName);
            reservation.SourceUrl = NormalizeOptional(SourceUrl);
        }

        private static string? NormalizeOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static string NormalizeRequiredText(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        }
    }

    public sealed class TripForm
    {
        public Guid? Id { get; set; }

        [StringLength(160, ErrorMessage = "El external id no puede superar 160 caracteres.")]
        public string? ExternalId { get; set; }

        [Required(ErrorMessage = "Selecciona un usuario.")]
        public Guid UserId { get; set; }

        [Required(ErrorMessage = "Selecciona un destino.")]
        public Guid DestinationId { get; set; }

        [StringLength(160, ErrorMessage = "El viajero no puede superar 160 caracteres.")]
        public string TravelerName { get; set; } = string.Empty;

        [Required(ErrorMessage = "La fecha de inicio es obligatoria.")]
        public DateOnly StartsOn { get; set; }

        [Required(ErrorMessage = "La fecha final es obligatoria.")]
        public DateOnly EndsOn { get; set; }

        [StringLength(120, ErrorMessage = "La zona horaria no puede superar 120 caracteres.")]
        public string? TimeZoneId { get; set; } = "UTC";

        // Validate the normalized value in OnPostSaveTripAsync, including blank edits.
        public string? AccessPin { get; set => field = NormalizePin(value); }

        public static TripForm FromEntity(Trip trip)
        {
            return new TripForm
            {
                Id = trip.Id,
                ExternalId = trip.ExternalId,
                UserId = trip.AppUserId ?? Guid.Empty,
                DestinationId = trip.DestinationId,
                TravelerName = trip.TravelerName,
                StartsOn = trip.StartsOn,
                EndsOn = trip.EndsOn,
                TimeZoneId = trip.TimeZoneId,
                AccessPin = string.Empty
            };
        }

        public void ApplyTo(Trip trip, IPasswordHasher<Trip> pinHasher, string? normalizedPin)
        {
            trip.ExternalId = string.IsNullOrWhiteSpace(ExternalId) ? null : ExternalId.Trim();
            trip.DestinationId = DestinationId;
            trip.TravelerName = (TravelerName ?? string.Empty).Trim();
            trip.StartsOn = StartsOn;
            trip.EndsOn = EndsOn;
            trip.TimeZoneId = string.IsNullOrWhiteSpace(TimeZoneId) ? "UTC" : TimeZoneId.Trim();
            if (!string.IsNullOrWhiteSpace(normalizedPin))
            {
                trip.AccessPinHash = pinHasher.HashPassword(trip, normalizedPin);
                trip.AccessPinUpdatedAt = DateTimeOffset.UtcNow;
            }
        }
    }
}
