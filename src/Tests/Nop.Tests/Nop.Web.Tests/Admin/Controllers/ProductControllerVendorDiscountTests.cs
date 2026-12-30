using Moq;
using Nop.Core;
using Nop.Core.Domain.Catalog;
using Nop.Core.Domain.Common;
using Nop.Core.Domain.Customers;
using Nop.Core.Domain.Directory;
using Nop.Core.Domain.Discounts;
using Nop.Core.Domain.Localization;
using Nop.Core.Domain.Media;
using Nop.Core.Domain.Tax;
using Nop.Core.Domain.Vendors;
using Nop.Services.Catalog;
using Nop.Services.Discounts;
using Nop.Web.Areas.Admin.Controllers;
using Nop.Web.Areas.Admin.Models.Catalog;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Admin.Controllers;

[TestFixture]
public class ProductControllerVendorDiscountTests
{
    private Mock<IDiscountService> _discountService;
    private Mock<IProductService> _productService;
    private Mock<IWorkContext> _workContext;

    private readonly Vendor _vendor = new() { Id = 10 };
    private readonly Product _product = new() { Id = 100, VendorId = 10, Name = "Vendor product" };
    private readonly Discount _storeDiscount = new() { Id = 1, Name = "Store sale", VendorId = null, DiscountType = DiscountType.AssignedToSkus };
    private readonly Discount _vendorDiscount = new() { Id = 2, Name = "Vendor sale", VendorId = 10, DiscountType = DiscountType.AssignedToSkus };

    [SetUp]
    public void SetUp()
    {
        _discountService = new Mock<IDiscountService>();
        _productService = new Mock<IProductService>();
        _workContext = new Mock<IWorkContext>();

        _workContext.Setup(service => service.GetCurrentVendorAsync()).ReturnsAsync(_vendor);
        _discountService.Setup(service => service.GetAllDiscountsAsync(
                DiscountType.AssignedToSkus, null, null, true, null, null, null, 0))
            .ReturnsAsync(new List<Discount> { _storeDiscount, _vendorDiscount });
        _productService.Setup(service => service.GetDiscountAppliedToProductAsync(_product.Id, _storeDiscount.Id))
            .ReturnsAsync(new DiscountProductMapping { EntityId = _product.Id, DiscountId = _storeDiscount.Id });
        _productService.Setup(service => service.GetDiscountAppliedToProductAsync(_product.Id, _vendorDiscount.Id))
            .ReturnsAsync((DiscountProductMapping)null);
        _productService.Setup(service => service.UpdateProductAsync(It.IsAny<Product>())).Returns(Task.CompletedTask);
        _productService.Setup(service => service.InsertDiscountProductMappingAsync(It.IsAny<DiscountProductMapping>())).Returns(Task.CompletedTask);
        _productService.Setup(service => service.DeleteDiscountProductMappingAsync(It.IsAny<DiscountProductMapping>())).Returns(Task.CompletedTask);
    }

    [Test]
    public async Task VendorSaveKeepsStoreDiscountAndCanAddOwn()
    {
        var model = new ProductModel { Id = _product.Id };
        model.SelectedDiscountIds.Add(_vendorDiscount.Id);

        await CreateController().SaveDiscountsAsync(_product, model);

        _productService.Verify(service => service.DeleteDiscountProductMappingAsync(It.IsAny<DiscountProductMapping>()), Times.Never);
        _productService.Verify(service => service.InsertDiscountProductMappingAsync(
            It.Is<DiscountProductMapping>(mapping => mapping.EntityId == _product.Id && mapping.DiscountId == _vendorDiscount.Id)), Times.Once);
    }

    [Test]
    public async Task VendorSaveCannotAttachStoreDiscount()
    {
        _productService.Setup(service => service.GetDiscountAppliedToProductAsync(_product.Id, _storeDiscount.Id))
            .ReturnsAsync((DiscountProductMapping)null);

        var model = new ProductModel { Id = _product.Id };
        model.SelectedDiscountIds.Add(_storeDiscount.Id);

        await CreateController().SaveDiscountsAsync(_product, model);

        _productService.Verify(service => service.InsertDiscountProductMappingAsync(It.IsAny<DiscountProductMapping>()), Times.Never);
        _productService.Verify(service => service.DeleteDiscountProductMappingAsync(It.IsAny<DiscountProductMapping>()), Times.Never);
    }

    [Test]
    public async Task VendorSaveCanRemoveOwnDiscountOnly()
    {
        var vendorMapping = new DiscountProductMapping { EntityId = _product.Id, DiscountId = _vendorDiscount.Id };
        _productService.Setup(service => service.GetDiscountAppliedToProductAsync(_product.Id, _vendorDiscount.Id))
            .ReturnsAsync(vendorMapping);

        await CreateController().SaveDiscountsAsync(_product, new ProductModel { Id = _product.Id });

        _productService.Verify(service => service.DeleteDiscountProductMappingAsync(
            It.Is<DiscountProductMapping>(mapping => mapping.DiscountId == _vendorDiscount.Id)), Times.Once);
        _productService.Verify(service => service.DeleteDiscountProductMappingAsync(
            It.Is<DiscountProductMapping>(mapping => mapping.DiscountId == _storeDiscount.Id)), Times.Never);
    }

    private TestProductController CreateController()
    {
        return new TestProductController(_discountService.Object, _productService.Object, _workContext.Object);
    }

    private sealed class TestProductController : ProductController
    {
        public TestProductController(IDiscountService discountService, IProductService productService, IWorkContext workContext)
            : base(
                new AdminAreaSettings(),
                new CustomerSettings(),
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                discountService,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                productService,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                workContext,
                new CurrencySettings(),
                new LocalizationSettings(),
                new MediaSettings(),
                new TaxSettings(),
                new VendorSettings())
        {
        }

        public Task SaveDiscountsAsync(Product product, ProductModel model)
        {
            return SaveDiscountMappingsAsync(product, model);
        }
    }
}
