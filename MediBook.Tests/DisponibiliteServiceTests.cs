using MediBook.Data;
using MediBook.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WebApplication2.Models;
using Xunit;

namespace MediBook.Tests;

public sealed class DisponibiliteServiceTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly AppDbContext context;
    private readonly DisponibiliteService service;
    private readonly int medecinId;
    private readonly int autreMedecinId;
    private readonly DateTime neufHeures = DateTime.Today.AddDays(7).AddHours(9);

    public DisponibiliteServiceTests()
    {
        connection.Open();
        context = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        // Migrate (et non EnsureCreated) : vérifie aussi les migrations.
        context.Database.Migrate();

        var specialite = new Specialite { Libelle = "Test" };
        var medecin = new Medecin { Nom = "A", Prenom = "A", Specialite = specialite };
        var autre = new Medecin { Nom = "B", Prenom = "B", Specialite = specialite };
        context.AddRange(medecin, autre, new ApplicationUser { Id = "patient", UserName = "patient" });
        context.SaveChanges();
        medecinId = medecin.Id;
        autreMedecinId = autre.Id;
        service = new DisponibiliteService(context);
    }

    public void Dispose()
    {
        context.Dispose();
        connection.Dispose();
    }

    private async Task<int> CreerAsync(DateTime debut, int duree = 30)
    {
        var resultat = await service.AjouterAsync(medecinId, debut, duree);
        Assert.Equal(EtatOperation.Succes, resultat.Etat);
        return (await context.CreneauxMedecin.SingleAsync(c => c.MedecinId == medecinId && c.DateHeure == debut)).Id;
    }

    private async Task<RendezVous> ReserverAsync(int? creneauId, DateTime debut, StatutRendezVous statut)
    {
        var rendezVous = new RendezVous
        {
            PatientId = "patient",
            MedecinId = medecinId,
            CreneauId = creneauId,
            DateHeure = debut,
            Statut = statut
        };
        context.RendezVous.Add(rendezVous);
        await context.SaveChangesAsync();
        return rendezVous;
    }

    [Theory]
    [InlineData(0, 30)]   // même heure
    [InlineData(15, 30)]  // commence pendant
    [InlineData(-15, 30)] // finit pendant
    [InlineData(-15, 90)] // englobe
    [InlineData(10, 10)]  // à l'intérieur
    public async Task Ajout_refuse_les_chevauchements(int decalage, int duree)
    {
        await CreerAsync(neufHeures);
        var resultat = await service.AjouterAsync(medecinId, neufHeures.AddMinutes(decalage), duree);
        Assert.Equal(EtatOperation.Refuse, resultat.Etat);
        Assert.Equal(1, await context.CreneauxMedecin.CountAsync());
    }

    [Fact]
    public async Task Ajout_accepte_creneaux_contigus_et_autre_medecin()
    {
        await CreerAsync(neufHeures);
        await CreerAsync(neufHeures.AddMinutes(30));
        await CreerAsync(neufHeures.AddMinutes(-30));
        var autre = await service.AjouterAsync(autreMedecinId, neufHeures, 30);
        Assert.Equal(EtatOperation.Succes, autre.Etat);
    }

    [Theory]
    [InlineData(30, 5)]
    [InlineData(30, 500)]
    [InlineData(-20000, 30)] // dans le passé
    public async Task Ajout_refuse_valeurs_invalides(int decalage, int duree)
    {
        var resultat = await service.AjouterAsync(medecinId, neufHeures.AddMinutes(decalage), duree);
        Assert.Equal(EtatOperation.Refuse, resultat.Etat);
    }

    [Fact]
    public async Task Modification_deplace_le_creneau_et_ignore_lui_meme()
    {
        var id = await CreerAsync(neufHeures);
        var resultat = await service.ModifierAsync(medecinId, id, neufHeures.AddMinutes(15), 45);
        Assert.Equal(EtatOperation.Succes, resultat.Etat);
        var creneau = await context.CreneauxMedecin.SingleAsync();
        Assert.Equal(neufHeures.AddMinutes(15), creneau.DateHeure);
        Assert.Equal(45, creneau.DureeMinutes);

        resultat = await service.ModifierAsync(medecinId, creneau.Id, creneau.DateHeure, 60);
        Assert.Equal(EtatOperation.Succes, resultat.Etat);
    }

    [Fact]
    public async Task Modification_refuse_chevauchement()
    {
        await CreerAsync(neufHeures);
        var id = await CreerAsync(neufHeures.AddHours(1));
        var resultat = await service.ModifierAsync(medecinId, id, neufHeures.AddMinutes(15), 30);
        Assert.Equal(EtatOperation.Refuse, resultat.Etat);
    }

    [Theory]
    [InlineData(StatutRendezVous.Planifie)]
    [InlineData(StatutRendezVous.Confirme)]
    public async Task Creneau_reserve_ni_modifiable_ni_supprimable(StatutRendezVous statut)
    {
        var id = await CreerAsync(neufHeures);
        await ReserverAsync(id, neufHeures, statut);

        Assert.Equal(EtatOperation.Refuse, (await service.ModifierAsync(medecinId, id, neufHeures.AddHours(2), 30)).Etat);
        Assert.Equal(EtatOperation.Refuse, (await service.SupprimerAsync(medecinId, id)).Etat);
        Assert.Equal(1, await context.CreneauxMedecin.CountAsync());
    }

    [Fact]
    public async Task Suppression_libre_ok_mais_pas_par_un_autre_medecin()
    {
        var id = await CreerAsync(neufHeures);
        Assert.Equal(EtatOperation.Introuvable, (await service.SupprimerAsync(autreMedecinId, id)).Etat);
        Assert.Equal(EtatOperation.Succes, (await service.SupprimerAsync(medecinId, id)).Etat);
        Assert.Equal(0, await context.CreneauxMedecin.CountAsync());
    }

    [Fact]
    public async Task Patient_ne_voit_que_les_creneaux_disponibles()
    {
        var libre = await CreerAsync(neufHeures);
        var reserve = await CreerAsync(neufHeures.AddHours(1));
        await CreerAsync(neufHeures.AddHours(2));
        await ReserverAsync(reserve, neufHeures.AddHours(1), StatutRendezVous.Confirme);
        await ReserverAsync(null, neufHeures.AddHours(2), StatutRendezVous.Confirme);
        context.CreneauxMedecin.Add(new CreneauMedecin { MedecinId = medecinId, DateHeure = DateTime.Now.AddDays(-1) });
        await context.SaveChangesAsync();

        var ids = await DisponibiliteService.Disponibles(context).Select(c => c.Id).ToListAsync();

        Assert.Equal(libre, Assert.Single(ids));
    }
}
