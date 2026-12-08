using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using Moq;
using Nop.Core;
using Nop.Core.Domain.Catalog;
using Nop.Core.Domain.Common;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Directory;
using Nop.Core.Domain.Localization;
using Nop.Core.Domain.Media;
using Nop.Core.Domain.Orders;
using Nop.Core.Domain.Tax;
using Nop.Core.Domain.Vendors;
using Nop.Core.Infrastructure.Mapper;
using Nop.Services.Catalog;
using Nop.Services.Localization;
using Nop.Services.Media;
using Nop.Services.Messages;
using Nop.Services.Orders;
using Nop.Web.Areas.Admin.Controllers;
using Nop.Web.Areas.Admin.Infrastructure.Mapper;
using Nop.Web.Areas.Admin.Models.Catalog;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Admin.Controllers;

[TestFixture]
public class ProductControllerVendorAttributeTests
{
    private Mock<ILocalizationService> _localizationService;
    private Mock<INotificationService> _notificationService;
    private Mock<IPictureService> _pictureService;
    private Mock<IProductAttributeParser> _productAttributeParser;
    private Mock<IProductAttributeService> _productAttributeService;
    private Mock<IProductService> _productService;
    private Mock<IShoppingCartService> _shoppingCartService;
    private Mock<IWorkContext> _workContext;

    private readonly Vendor _vendor = new() { Id = 10 };
    private readonly Product _ownProduct = new() { Id = 100, VendorId = 10, Name = "Own" };
    private readonly Product _otherProduct = new() { Id = 200, VendorId = 20, Name = "Other" };

    [OneTimeSetUp]
    public void InitMapper()
    {
        var config = new List<IOrderedMapperProfile> { new AdminMapperConfiguration() };
        MapperConfiguration.Init(config.OrderBy(p => p.Order));
    }

    [SetUp]
    public void SetUp()
    {
        _localizationService = new Mock<ILocalizationService>();
        _notificationService = new Mock<INotificationService>();
        _pictureService = new Mock<IPictureService>();
        _productAttributeParser = new Mock<IProductAttributeParser>();
        _productAttributeService = new Mock<IProductAttributeService>();
        _productService = new Mock<IProductService>();
        _shoppingCartService = new Mock<IShoppingCartService>();
        _workContext = new Mock<IWorkContext>();

        _localizationService.Setup(s => s.GetResourceAsync(It.IsAny<string>())).ReturnsAsync("ok");
        _workContext.Setup(s => s.GetCurrentVendorAsync()).ReturnsAsync(_vendor);
        _workContext.Setup(s => s.GetCurrentCustomerAsync()).ReturnsAsync(new Customer());
        _productService.Setup(s => s.GetProductByIdAsync(_ownProduct.Id)).ReturnsAsync(_ownProduct);
        _productService.Setup(s => s.GetProductByIdAsync(_otherProduct.Id)).ReturnsAsync(_otherProduct);
        _productAttributeService.Setup(s => s.GetProductAttributeMappingsByProductIdAsync(It.IsAny<int>()))
            .ReturnsAsync(new List<ProductAttributeMapping>());
        _productAttributeService.Setup(s => s.UpdateProductAttributeMappingAsync(It.IsAny<ProductAttributeMapping>()))
            .Returns(Task.CompletedTask);
        _productAttributeService.Setup(s => s.UpdateProductAttributeValueAsync(It.IsAny<ProductAttributeValue>()))
            .Returns(Task.CompletedTask);
        _productAttributeService.Setup(s => s.InsertProductAttributeValueAsync(It.IsAny<ProductAttributeValue>()))
            .Returns(Task.CompletedTask);
        _productAttributeService.Setup(s => s.GetProductAttributeValuePicturesAsync(It.IsAny<int>()))
            .ReturnsAsync(new List<ProductAttributeValuePicture>());
        _productAttributeService.Setup(s => s.DeleteProductAttributeValuePicturesAsync(It.IsAny<IList<ProductAttributeValuePicture>>()))
            .Returns(Task.CompletedTask);
        _pictureService.Setup(s => s.GetPicturesByProductIdAsync(It.IsAny<int>(), It.IsAny<int>()))
            .ReturnsAsync(new List<Picture>());
    }

    [Test]
    public async Task MappingEditKeepsMappingOnTheAuthorizedProduct()
    {
        var mapping = new ProductAttributeMapping
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            ProductAttributeId = 3,
            AttributeControlType = AttributeControlType.DropdownList
        };
        _productAttributeService.Setup(s => s.GetProductAttributeMappingByIdAsync(mapping.Id)).ReturnsAsync(mapping);

        var model = new ProductAttributeMappingModel
        {
            Id = mapping.Id,
            ProductId = _otherProduct.Id,
            ProductAttributeId = mapping.ProductAttributeId,
            IsRequired = true,
            TextPrompt = "Size"
        };

        var result = await CreateController().ProductAttributeMappingEdit(model, true, new FormCollection(new Dictionary<string, StringValues>()));

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        _productAttributeService.Verify(s => s.UpdateProductAttributeMappingAsync(
            It.Is<ProductAttributeMapping>(saved => saved.Id == mapping.Id && saved.ProductId == _ownProduct.Id && saved.IsRequired && saved.TextPrompt == "Size")),
            Times.AtLeastOnce);
    }

    [Test]
    public async Task ValueEditKeepsPriceAdjustmentOnTheAuthorizedMapping()
    {
        var mapping = new ProductAttributeMapping
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            AttributeControlType = AttributeControlType.DropdownList
        };
        var value = new ProductAttributeValue
        {
            Id = 7,
            ProductAttributeMappingId = mapping.Id,
            Name = "Discount",
            PriceAdjustment = 0
        };
        _productAttributeService.Setup(s => s.GetProductAttributeMappingByIdAsync(mapping.Id)).ReturnsAsync(mapping);
        _productAttributeService.Setup(s => s.GetProductAttributeValueByIdAsync(value.Id)).ReturnsAsync(value);

        var model = new ProductAttributeValueModel
        {
            Id = value.Id,
            ProductAttributeMappingId = 99,
            Name = "Discount",
            PriceAdjustment = -900m,
            IsPreSelected = true,
            AttributeValueTypeId = (int)AttributeValueType.Simple
        };

        var result = await CreateController().ProductAttributeValueEditPopup(model);

        Assert.That(result, Is.InstanceOf<ViewResult>());
        _productAttributeService.Verify(s => s.UpdateProductAttributeValueAsync(
            It.Is<ProductAttributeValue>(saved =>
                saved.Id == value.Id &&
                saved.ProductAttributeMappingId == mapping.Id &&
                saved.PriceAdjustment == -900m &&
                saved.IsPreSelected)),
            Times.Once);
    }

    [Test]
    public async Task ValueEditRejectsAnotherVendorsAssociatedProduct()
    {
        var mapping = new ProductAttributeMapping
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            AttributeControlType = AttributeControlType.DropdownList
        };
        var value = new ProductAttributeValue { Id = 7, ProductAttributeMappingId = mapping.Id };
        _productAttributeService.Setup(s => s.GetProductAttributeMappingByIdAsync(mapping.Id)).ReturnsAsync(mapping);
        _productAttributeService.Setup(s => s.GetProductAttributeValueByIdAsync(value.Id)).ReturnsAsync(value);

        var model = new ProductAttributeValueModel
        {
            Id = value.Id,
            ProductAttributeMappingId = mapping.Id,
            AttributeValueTypeId = (int)AttributeValueType.AssociatedToProduct,
            AssociatedProductId = _otherProduct.Id,
            Name = "Bundle"
        };

        var result = await CreateController().ProductAttributeValueEditPopup(model);

        var redirect = result as RedirectToActionResult;
        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect.ActionName, Is.EqualTo("List"));
        _productAttributeService.Verify(s => s.UpdateProductAttributeValueAsync(It.IsAny<ProductAttributeValue>()), Times.Never);
    }

    [Test]
    public async Task ValueCreateRejectsAnotherVendorsAssociatedProduct()
    {
        var mapping = new ProductAttributeMapping
        {
            Id = 5,
            ProductId = _ownProduct.Id,
            AttributeControlType = AttributeControlType.DropdownList
        };
        _productAttributeService.Setup(s => s.GetProductAttributeMappingByIdAsync(mapping.Id)).ReturnsAsync(mapping);

        var model = new ProductAttributeValueModel
        {
            ProductAttributeMappingId = mapping.Id,
            AttributeValueTypeId = (int)AttributeValueType.AssociatedToProduct,
            AssociatedProductId = _otherProduct.Id,
            Name = "Bundle"
        };

        var result = await CreateController().ProductAttributeValueCreatePopup(model);

        var redirect = result as RedirectToActionResult;
        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect.ActionName, Is.EqualTo("List"));
        _productAttributeService.Verify(s => s.InsertProductAttributeValueAsync(It.IsAny<ProductAttributeValue>()), Times.Never);
    }

    [Test]
    public async Task CombinationEditKeepsOverriddenPriceOnTheAuthorizedProduct()
    {
        var combination = new ProductAttributeCombination
        {
            Id = 8,
            ProductId = _ownProduct.Id,
            StockQuantity = 3,
            OverriddenPrice = 1m
        };
        _productAttributeService.Setup(s => s.GetProductAttributeCombinationByIdAsync(combination.Id)).ReturnsAsync(combination);
        _productAttributeService.Setup(s => s.GetProductAttributeCombinationPicturesAsync(combination.Id))
            .ReturnsAsync(new List<ProductAttributeCombinationPicture>());
        _productAttributeService.Setup(s => s.UpdateProductAttributeCombinationAsync(It.IsAny<ProductAttributeCombination>()))
            .Returns(Task.CompletedTask);
        _productAttributeParser.Setup(s => s.FindProductAttributeCombinationAsync(It.IsAny<Product>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((ProductAttributeCombination)null);
        _shoppingCartService.Setup(s => s.GetShoppingCartItemAttributeWarningsAsync(
                It.IsAny<Customer>(), It.IsAny<ShoppingCartType>(), It.IsAny<Product>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(new List<string>());
        _productService.Setup(s => s.AddStockQuantityHistoryEntryAsync(
                It.IsAny<Product>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int?>()))
            .Returns(Task.CompletedTask);

        var model = new ProductAttributeCombinationModel
        {
            Id = combination.Id,
            ProductId = _otherProduct.Id,
            StockQuantity = 3,
            OverriddenPrice = 1m
        };

        var result = await CreateCombinationController().ProductAttributeCombinationEditPopup(model, new FormCollection(new Dictionary<string, StringValues>()));

        Assert.That(result, Is.InstanceOf<ViewResult>());
        _productAttributeService.Verify(s => s.UpdateProductAttributeCombinationAsync(
            It.Is<ProductAttributeCombination>(saved => saved.Id == combination.Id && saved.ProductId == _ownProduct.Id && saved.OverriddenPrice == 1m)),
            Times.Once);
    }

    private ProductController CreateController()
    {
        return new ProductController(
            new AdminAreaSettings(),
            new CustomerSettings(),
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            _localizationService.Object,
            null, null, null,
            _notificationService.Object,
            null, null,
            _pictureService.Object,
            null, null,
            _productAttributeParser.Object,
            _productAttributeService.Object,
            null,
            _productService.Object,
            null, null,
            _shoppingCartService.Object,
            null, null, null, null, null, null, null, null,
            _workContext.Object,
            new CurrencySettings(),
            new LocalizationSettings(),
            new MediaSettings(),
            new TaxSettings(),
            new VendorSettings());
    }

    private ProductController CreateCombinationController()
    {
        return new CombinationProductController(
            new AdminAreaSettings(),
            new CustomerSettings(),
            _localizationService.Object,
            _notificationService.Object,
            _pictureService.Object,
            _productAttributeParser.Object,
            _productAttributeService.Object,
            _productService.Object,
            _shoppingCartService.Object,
            _workContext.Object);
    }

    private sealed class CombinationProductController : ProductController
    {
        public CombinationProductController(AdminAreaSettings adminAreaSettings,
            CustomerSettings customerSettings,
            ILocalizationService localizationService,
            INotificationService notificationService,
            IPictureService pictureService,
            IProductAttributeParser productAttributeParser,
            IProductAttributeService productAttributeService,
            IProductService productService,
            IShoppingCartService shoppingCartService,
            IWorkContext workContext)
            : base(adminAreaSettings, customerSettings,
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                localizationService,
                null, null, null,
                notificationService,
                null, null,
                pictureService,
                null, null,
                productAttributeParser,
                productAttributeService,
                null,
                productService,
                null, null,
                shoppingCartService,
                null, null, null, null, null, null, null, null,
                workContext,
                new CurrencySettings(),
                new LocalizationSettings(),
                new MediaSettings(),
                new TaxSettings(),
                new VendorSettings())
        {
        }

        protected override Task<string> GetAttributesXmlForProductAttributeCombinationAsync(IFormCollection form, List<string> warnings, int productId)
        {
            return Task.FromResult("<Attributes />");
        }
    }
}
