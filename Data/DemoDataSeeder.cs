using Microsoft.EntityFrameworkCore;
using WebApplication2.Models;

namespace MediBook.Data;

public static class DemoDataSeeder
{
    private static readonly (string Prenom, string Nom, string Specialite, string Cabinet)[] DemoDoctors =
    [
        ("Amina", "El Idrissi", "Médecine générale", "Cabinet de démonstration — Casablanca"),
        ("Youssef", "Benjelloun", "Cardiologie", "Cabinet de démonstration — Rabat"),
        ("Salma", "Alaoui", "Dermatologie", "Cabinet de démonstration — Marrakech"),
        ("Omar", "Berrada", "Pédiatrie", "Cabinet de démonstration — Fès")
    ];

    private static readonly TimeSpan[] DemoSlotTimes =
    [
        new(9, 0, 0),
        new(11, 0, 0),
        new(14, 30, 0)
    ];

    public static async Task SeedAsync(AppDbContext context)
    {
        if (!await context.Medecins.AnyAsync())
        {
            var specialties = await context.Specialites.ToListAsync();
            var doctors = new List<Medecin>();

            foreach (var demoDoctor in DemoDoctors)
            {
                var specialty = specialties.FirstOrDefault(
                    item => item.Libelle == demoDoctor.Specialite);

                if (specialty is null)
                {
                    specialty = new Specialite { Libelle = demoDoctor.Specialite };
                    specialties.Add(specialty);
                    context.Specialites.Add(specialty);
                }

                doctors.Add(new Medecin
                {
                    Prenom = demoDoctor.Prenom,
                    Nom = demoDoctor.Nom,
                    Cabinet = demoDoctor.Cabinet,
                    Specialite = specialty,
                    IsDemo = true
                });
            }

            context.Medecins.AddRange(doctors);
            await context.SaveChangesAsync();
        }

        await SeedUpcomingSlotsAsync(context);
    }

    private static async Task SeedUpcomingSlotsAsync(AppDbContext context)
    {
        var demoDoctors = await context.Medecins
            .Where(medecin => medecin.IsDemo)
            .Select(medecin => medecin.Id)
            .ToListAsync();

        if (demoDoctors.Count == 0)
        {
            return;
        }

        var now = DateTime.Now;
        await context.CreneauxMedecin
            .Where(creneau =>
                demoDoctors.Contains(creneau.MedecinId)
                && creneau.DateHeure <= now
                && !context.RendezVous.Any(rendezVous => rendezVous.CreneauId == creneau.Id))
            .ExecuteDeleteAsync();

        var startDate = DateTime.Today;
        var endDate = startDate.AddDays(21);
        var existingSlots = await context.CreneauxMedecin
            .Where(creneau =>
                demoDoctors.Contains(creneau.MedecinId)
                && creneau.DateHeure >= startDate
                && creneau.DateHeure < endDate)
            .Select(creneau => new { creneau.MedecinId, creneau.DateHeure })
            .ToListAsync();
        var existingSlotKeys = existingSlots
            .Select(slot => (slot.MedecinId, slot.DateHeure))
            .ToHashSet();

        var slotsToAdd = new List<CreneauMedecin>();
        for (var dayOffset = 0; dayOffset < 21; dayOffset++)
        {
            var date = startDate.AddDays(dayOffset);
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            foreach (var time in DemoSlotTimes)
            {
                var dateTime = date.Add(time);
                if (dateTime <= now)
                {
                    continue;
                }

                foreach (var doctorId in demoDoctors)
                {
                    if (existingSlotKeys.Add((doctorId, dateTime)))
                    {
                        slotsToAdd.Add(new CreneauMedecin
                        {
                            MedecinId = doctorId,
                            DateHeure = dateTime
                        });
                    }
                }
            }
        }

        if (slotsToAdd.Count > 0)
        {
            context.CreneauxMedecin.AddRange(slotsToAdd);
            await context.SaveChangesAsync();
        }
    }
}
