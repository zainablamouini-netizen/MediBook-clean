namespace MediBook.ViewModels;

public class DoctorDirectoryItemViewModel
{
    public int Id { get; set; }

    public string Nom { get; set; } = string.Empty;

    public string Prenom { get; set; } = string.Empty;

    public string? Telephone { get; set; }

    public string? Cabinet { get; set; }

    public string Specialite { get; set; } = string.Empty;

    public bool IsDemo { get; set; }

    public List<DateTime> AvailableSlots { get; set; } = new();
}
