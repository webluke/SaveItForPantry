using System.ComponentModel.DataAnnotations;

namespace SaveItForPantry.Data
{
    public class Location
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string Name { get; set; } = string.Empty;

        public List<LocationItem> LocationItems { get; set; } = new();
    }
}
