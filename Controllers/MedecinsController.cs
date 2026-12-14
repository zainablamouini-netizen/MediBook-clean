using MediBook.Data;
using MediBook.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApplication2.Models;

namespace MediBook.Controllers;

public class MedecinsController(AppDbContext context) : Controller
{
    public async Task<IActionResult> Index()
    {
        var medecins = await context.Medecins
            .Include(medecin => medecin.Specialite)
            .Include(medecin => medecin.Creneaux)
            .OrderBy(medecin => medecin.Nom)
            .ThenBy(medecin => medecin.Prenom)
            .ToListAsync();

        var bookedSlotIds = await context.RendezVous
            .Where(rendezVous =>
                rendezVous.CreneauId.HasValue
                && rendezVous.Statut != StatutRendezVous.Annule)
            .Select(rendezVous => rendezVous.CreneauId!.Value)
            .ToHashSetAsync();
        var now = DateTime.Now;
        var model = medecins.Select(medecin => new DoctorDirectoryItemViewModel
        {
            Id = medecin.Id,
            Nom = medecin.Nom,
            Prenom = medecin.Prenom,
            Telephone = medecin.Telephone,
            Cabinet = medecin.Cabinet,
            Specialite = medecin.Specialite.Libelle,
            IsDemo = medecin.IsDemo,
            AvailableSlots = medecin.Creneaux
                .Where(creneau =>
                    creneau.DateHeure > now
                    && !bookedSlotIds.Contains(creneau.Id))
                .OrderBy(creneau => creneau.DateHeure)
                .Take(3)
                .Select(creneau => creneau.DateHeure)
                .ToList()
        }).ToList();

        return View(model);
    }
}
