using System.ComponentModel.DataAnnotations;

namespace MyGamingMap.API.Models.Requests;

public sealed record UpdateNpssoRequest(
    [param: Required]
    [param: StringLength(64, MinimumLength = 64)]
    string Npsso);