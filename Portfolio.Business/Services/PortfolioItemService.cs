using Portfolio.Business.Providers.Content;

namespace Portfolio.Business.Services
{
    public interface IPortfolioItemService
    {
        Models.Portfolio Portfolio { get; }
    }

    public abstract class PortfolioItemService
        : IPortfolioItemService
    {
        protected readonly IPortfolioContentProvider _contentProvider;

        public PortfolioItemService(IPortfolioContentProvider contentProvider)
        {
            _contentProvider = contentProvider;
        }

        // Content is held in memory by the provider (a singleton), which replaces it as a whole when the content files change
        public Models.Portfolio Portfolio => _contentProvider.Portfolio;
    }
}
