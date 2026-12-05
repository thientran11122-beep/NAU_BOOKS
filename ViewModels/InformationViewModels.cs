namespace NAU_BOOKS.Web.ViewModels;

public sealed class InformationHeaderViewModel
{
    public string Title { get; set; } = string.Empty;

    public string Intro { get; set; } = string.Empty;
}

public sealed class InformationPageViewModel
{
    public InformationHeaderViewModel Header { get; set; } = new();
}

public sealed class ContactPageViewModel
{
    public InformationHeaderViewModel Header { get; set; } = new();

    public ContactFormViewModel Form { get; set; } = new();

    public NAU_BOOKS.Web.Models.SiteSettings? SiteSettings { get; set; }

    public string? SuccessMessage { get; set; }
}

public sealed class InformationNewsItemViewModel
{
    public string Slug { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string ImageUrl { get; set; } = string.Empty;

    public DateTime PublishedAt { get; set; }
}

public sealed class NewsListViewModel
{
    public InformationHeaderViewModel Header { get; set; } = new();

    public IReadOnlyList<InformationNewsItemViewModel> Articles { get; set; } =
        Array.Empty<InformationNewsItemViewModel>();

    public int CurrentPage { get; set; }

    public int TotalPages { get; set; }
}

public sealed class NewsDetailsViewModel
{
    public InformationHeaderViewModel Header { get; set; } = new();

    public InformationNewsItemViewModel Article { get; set; } = new();
}
