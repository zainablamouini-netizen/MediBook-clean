using MediBook.Data;
using MediBook.ViewModels;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WebApplication2.Models;

namespace MediBook.Services;

public enum EtatOperation
{
    Succes,
    Refuse,
    Introuvable
}

public record ResultatCreneau(EtatOperation Etat, string Message);

/// <summary>Règles de gestion des disponibilités des médecins.</summary>
public class DisponibiliteService(AppDbContext context)
{
    /// <summary>Créneaux futurs qu'un patient peut réserver.</summary>
    public static IQueryable<CreneauMedecin> Disponibles(AppDbContext context)
    {
        var maintenant = DateTime.Now;
        return context.CreneauxMedecin.Where(creneau =>
            creneau.DateHeure > maintenant
            && !context.RendezVous.Any(rendezVous =>
                rendezVous.Statut != StatutRendezVous.Annule
                && (rendezVous.CreneauId == creneau.Id
                    || (rendezVous.MedecinId == creneau.MedecinId
                        && rendezVous.DateHeure == creneau.DateHeure))));
    }

    public async Task<List<CreneauStatutViewModel>> ListerAVenirAsync(int medecinId)
    {
        var maintenant = DateTime.Now;
        var creneaux = await context.CreneauxMedecin
            .Where(item => item.MedecinId == medecinId && item.DateHeure > maintenant)
            .OrderBy(item => item.DateHeure)
            .ToListAsync();
        var rendezVous = await context.RendezVous
            .Where(item =>
                item.MedecinId == medecinId
                && item.Statut != StatutRendezVous.Annule
                && item.DateHeure > maintenant)
            .ToListAsync();

        return creneaux
            .Select(creneau => new CreneauStatutViewModel(
                creneau,
                rendezVous
                    .FirstOrDefault(item => item.CreneauId == creneau.Id || item.DateHeure == creneau.DateHeure)
                    ?.Statut))
            .ToList();
    }

    public async Task<ResultatCreneau> AjouterAsync(int medecinId, DateTime debut, int dureeMinutes)
    {
        // Avec SQLite la transaction verrouille l'écriture : deux ajouts simultanés
        // ne peuvent pas passer tous les deux le contrôle de chevauchement.
        await using var transaction = await context.Database.BeginTransactionAsync();
        var erreur = await ValiderAsync(medecinId, debut, dureeMinutes, creneauIgnore: null);
        if (erreur is not null)
        {
            return Refus(erreur);
        }

        context.CreneauxMedecin.Add(new CreneauMedecin
        {
            MedecinId = medecinId,
            DateHeure = debut,
            DureeMinutes = dureeMinutes
        });
        return await EnregistrerAsync(transaction, "Le créneau a été ajouté à vos disponibilités.");
    }

    public async Task<ResultatCreneau> ModifierAsync(int medecinId, int id, DateTime debut, int dureeMinutes)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var creneau = await TrouverAsync(medecinId, id);
        if (creneau is null)
        {
            return Introuvable();
        }

        if (await StatutReservationAsync(creneau) is not null)
        {
            return Refus("Ce créneau est déjà réservé et ne peut pas être modifié.");
        }

        var erreur = await ValiderAsync(medecinId, debut, dureeMinutes, creneauIgnore: id);
        if (erreur is not null)
        {
            return Refus(erreur);
        }

        if (creneau.DateHeure == debut)
        {
            creneau.DureeMinutes = dureeMinutes;
        }
        else
        {
            // Nouvel identifiant : un patient ayant encore l'ancien horaire à l'écran
            // ne réserve pas la nouvelle heure sans le savoir.
            context.CreneauxMedecin.Remove(creneau);
            context.CreneauxMedecin.Add(new CreneauMedecin
            {
                MedecinId = medecinId,
                DateHeure = debut,
                DureeMinutes = dureeMinutes
            });
        }

        return await EnregistrerAsync(transaction, "Le créneau a été modifié.");
    }

    public async Task<ResultatCreneau> SupprimerAsync(int medecinId, int id)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var creneau = await TrouverAsync(medecinId, id);
        if (creneau is null)
        {
            return Introuvable();
        }

        var statut = await StatutReservationAsync(creneau);
        if (statut == StatutRendezVous.Confirme)
        {
            return Refus("Ce créneau est lié à un rendez-vous confirmé et ne peut pas être supprimé.");
        }

        if (statut is not null)
        {
            return Refus("Ce créneau est déjà réservé et ne peut pas être supprimé.");
        }

        context.CreneauxMedecin.Remove(creneau);
        return await EnregistrerAsync(transaction, "Le créneau a été supprimé.");
    }

    private Task<CreneauMedecin?> TrouverAsync(int medecinId, int id)
    {
        var maintenant = DateTime.Now;
        return context.CreneauxMedecin.FirstOrDefaultAsync(item =>
            item.Id == id && item.MedecinId == medecinId && item.DateHeure > maintenant);
    }

    private async Task<StatutRendezVous?> StatutReservationAsync(CreneauMedecin creneau)
    {
        var rendezVous = await context.RendezVous.FirstOrDefaultAsync(item =>
            item.Statut != StatutRendezVous.Annule
            && (item.CreneauId == creneau.Id
                || (item.MedecinId == creneau.MedecinId && item.DateHeure == creneau.DateHeure)));
        return rendezVous?.Statut;
    }

    private async Task<string?> ValiderAsync(int medecinId, DateTime debut, int dureeMinutes, int? creneauIgnore)
    {
        if (debut <= DateTime.Now)
        {
            return "Le créneau doit être dans le futur.";
        }

        if (dureeMinutes is < CreneauMedecin.DureeMin or > CreneauMedecin.DureeMax)
        {
            return $"La durée doit être comprise entre {CreneauMedecin.DureeMin} et {CreneauMedecin.DureeMax} minutes.";
        }

        var fin = debut.AddMinutes(dureeMinutes);
        var borne = debut.AddMinutes(-CreneauMedecin.DureeMax);
        var voisins = await context.CreneauxMedecin
            .AsNoTracking()
            .Where(item =>
                item.MedecinId == medecinId
                && item.Id != creneauIgnore
                && item.DateHeure > borne
                && item.DateHeure < fin)
            .ToListAsync();

        if (voisins.Any(item => item.DateHeure == debut))
        {
            return "Ce créneau existe déjà dans vos disponibilités.";
        }

        // Deux créneaux qui se suivent (09:00-09:30 puis 09:30-10:00) sont acceptés.
        var conflit = voisins.FirstOrDefault(item => item.DateHeure.AddMinutes(item.DureeMinutes) > debut);
        if (conflit is not null)
        {
            return $"Ce créneau chevauche celui de {conflit.DateHeure:HH:mm} à {conflit.DateHeure.AddMinutes(conflit.DureeMinutes):HH:mm}.";
        }

        // Rendez-vous actif sans créneau lié (par exemple réactivé par l'administration).
        var rendezVousSansCreneau = await context.RendezVous.AnyAsync(item =>
            item.MedecinId == medecinId
            && item.CreneauId == null
            && item.Statut != StatutRendezVous.Annule
            && item.DateHeure >= debut
            && item.DateHeure < fin);
        return rendezVousSansCreneau ? "Un rendez-vous existe déjà sur cet horaire." : null;
    }

    private async Task<ResultatCreneau> EnregistrerAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        string messageSucces)
    {
        try
        {
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException() is SqliteException { SqliteErrorCode: 19 })
        {
            context.ChangeTracker.Clear();
            return Refus("L'opération est en conflit avec les données existantes. Actualisez la page.");
        }

        return new ResultatCreneau(EtatOperation.Succes, messageSucces);
    }

    private static ResultatCreneau Refus(string message) => new(EtatOperation.Refuse, message);

    private static ResultatCreneau Introuvable() => new(EtatOperation.Introuvable, string.Empty);
}
