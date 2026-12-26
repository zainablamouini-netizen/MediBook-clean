using System.ComponentModel.DataAnnotations;

namespace WebApplication2.Models;

public class CreneauMedecin
{
    public int Id { get; set; }

    public int MedecinId { get; set; }

    public Medecin Medecin { get; set; } = null!;

    [Required]
    public DateTime DateHeure { get; set; }

    public const int DureeParDefaut = 30;

    public const int DureeMin = 10;

    public const int DureeMax = 240;

    [Range(DureeMin, DureeMax)]
    public int DureeMinutes { get; set; } = DureeParDefaut;
}
