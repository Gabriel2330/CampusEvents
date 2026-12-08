using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CampusEvents.ViewModels;

public class EventInputModel : IValidatableObject
{
    [Required]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string Description { get; set; } = string.Empty;

    [Display(Name = "Category")]
    [Required]
    [Range(1, int.MaxValue)]
    public int? CategoryId { get; set; }

    [Required]
    public string Location { get; set; } = string.Empty;

    [Display(Name = "Start date and time")]
    [Required]
    public DateTime? StartDateTime { get; set; }

    [Display(Name = "End date and time")]
    [Required]
    public DateTime? EndDateTime { get; set; }

    [Required]
    [Range(1, int.MaxValue)]
    public int? Capacity { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> CategoryOptions { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDateTime is { } start && EndDateTime is { } end && end <= start)
        {
            yield return new ValidationResult("End date and time must be after start date and time.",
                [nameof(EndDateTime)]);
        }
    }
}
