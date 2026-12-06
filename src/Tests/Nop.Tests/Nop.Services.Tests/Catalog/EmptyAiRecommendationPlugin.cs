using Nop.Core.Domain.Catalog;
using Nop.Services.ArtificialIntelligence;
using Nop.Services.Plugins;

namespace Nop.Tests.Nop.Services.Tests.Catalog;

/// <summary>
/// AI recommendation provider that never matches, so search fallback can be tested
/// </summary>
public class EmptyAiRecommendationPlugin : BasePlugin, IAiRecommendationPlugin
{
    public const string SystemName = "AIRecommendation.EmptyTest";

    public static int CallCount { get; set; }

    public Task<(List<int>, int)> SearchProductsAsync(string keywords, IList<int> categoryIds = null,
        IList<int> manufacturerIds = null, int productTagId = 0,
        IList<SpecificationAttributeOption> filteredSpecOptions = null, int pageIndex = 0,
        int pageSize = int.MaxValue)
    {
        CallCount++;
        return Task.FromResult<(List<int>, int)>(([], 0));
    }
}
