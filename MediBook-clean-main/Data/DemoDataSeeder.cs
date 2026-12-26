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
        ("Omar", "Berrada", "Pédiatrie", "Cabinet de démonstration — Fès"),
        ("Mehdi", "Tazi", "Ophtalmologie", "Cabinet de démonstration — Casablanca"),
        ("Imane", "Chraibi", "ORL", "Cabinet de démonstration — Rabat"),
        ("Hamza", "Lahlou", "Neurologie", "Cabinet de démonstration — Marrakech"),
        ("Kenza", "Amrani", "Gynécologie", "Cabinet de démonstration — Fès"),
        ("Rachid", "Fassi", "Orthopédie", "Cabinet de démonstration — Tanger"),
        ("Ghita", "Mansouri", "Endocrinologie", "Cabinet de démonstration — Agadir"),
        ("Adil", "Zniber", "Gastro-entérologie", "Cabinet de démonstration — Meknès"),
        ("Meryem", "Lakhdar", "Rhumatologie", "Cabinet de démonstration — Oujda"),
        ("Nabil", "Kabbaj", "Urologie", "Cabinet de démonstration — Kénitra"),
        ("Hajar", "El Fadili", "Pneumologie", "Cabinet de démonstration — Tétouan"),
        ("Anas", "El Gharbi", "Ophtalmologie", "Cabinet de démonstration — Safi"),
        ("Samira", "Belkacem", "Médecine générale", "Cabinet de démonstration — El Jadida"),
        ("Karim", "El Mansouri", "Cardiologie", "Cabinet de démonstration — Beni Mellal"),
        ("Sara", "Ouazzani", "Dermatologie", "Cabinet de démonstration — Nador"),
        ("Bilal", "Chafik", "Pédiatrie", "Cabinet de démonstration — Laâyoune"),
        ("Laila", "El Khatib", "Neurologie", "Cabinet de démonstration — Essaouira")
    ];

    private static readonly TimeSpan[] DemoSlotTimes =
    [
        new(9, 0, 0),
        new(11, 0, 0),
        new(14, 30, 0)
    ];

    public static async Task SeedAsync(AppDbContext context)
    {
        var hasRealDoctors = await context.Medecins.AnyAsync(medecin => !medecin.IsDemo);
        var hasDemoDoctors = await context.Medecins.AnyAsync(medecin => medecin.IsDemo);

        if (!hasRealDoctors || hasDemoDoctors)
        {
            var specialties = await context.Specialites.ToListAsync();
            var existingDemoDoctors = await context.Medecins
                .Where(medecin => medecin.IsDemo)
                .Select(medecin => new
                {
                    medecin.Prenom,
                    medecin.Nom,
                    Specialite = medecin.Specialite.Libelle
                })
                .ToListAsync();
            var existingDemoKeys = existingDemoDoctors
                .Select(medecin => (medecin.Prenom, medecin.Nom, medecin.Specialite))
                .ToHashSet();
            var doctors = new List<Medecin>();

            foreach (var demoDoctor in DemoDoctors)
            {
                if (!existingDemoKeys.Add((demoDoctor.Prenom, demoDoctor.Nom, demoDoctor.Specialite)))
                {
                    continue;
                }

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

            if (doctors.Count > 0)
            {
                context.Medecins.AddRange(doctors);
                await context.SaveChangesAsync();
            }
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
