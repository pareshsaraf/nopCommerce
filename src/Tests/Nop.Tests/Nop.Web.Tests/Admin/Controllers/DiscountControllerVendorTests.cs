using Microsoft.AspNetCore.Mvc;
using Moq;
using Nop.Core;
using Nop.Core.Domain.Catalog;
using Nop.Core.Domain.Discounts;
using Nop.Core.Domain.Logging;
using Nop.Core.Domain.Vendors;
using Nop.Core.Infrastructure.Mapper;
using Nop.Services.Catalog;
using Nop.Services.Discounts;
using Nop.Services.Localization;
using Nop.Services.Logging;
using Nop.Services.Messages;
using Nop.Services.Security;
using Nop.Web.Areas.Admin.Controllers;
using Nop.Web.Areas.Admin.Factories;
using Nop.Web.Areas.Admin.Infrastructure.Mapper;
using Nop.Web.Areas.Admin.Models.Discounts;
using Nop.Web.Framework.Mvc;
using NUnit.Framework;

namespace Nop.Tests.Nop.Web.Tests.Admin.Controllers;

[TestFixture]
public class DiscountControllerVendorTests
{
    private Mock<ICategoryService> _categoryService;
    private Mock<ICustomerActivityService> _customerActivityService;
    private Mock<IDiscountService> _discountService;
    private Mock<ILocalizationService> _localizationService;
    private Mock<IManufacturerService> _manufacturerService;
    private Mock<INotificationService> _notificationService;
    private Mock<IProductService> _productService;
    private Mock<IWorkContext> _workContext;
    private Vendor _vendor;

    [OneTimeSetUp]
    public void InitMapper()
    {
        if (MapperConfiguration.Mapper != null)
            return;

        var config = new List<IOrderedMapperProfile> { new AdminMapperConfiguration() };
        MapperConfiguration.Init(config.OrderBy(p => p.Order));
    }

    [SetUp]
    public void SetUp()
    {
        _categoryService = new Mock<ICategoryService>();
        _customerActivityService = new Mock<ICustomerActivityService>();
        _discountService = new Mock<IDiscountService>();
        _localizationService = new Mock<ILocalizationService>();
        _manufacturerService = new Mock<IManufacturerService>();
        _notificationService = new Mock<INotificationService>();
        _productService = new Mock<IProductService>();
        _workContext = new Mock<IWorkContext>();

        _vendor = new Vendor { Id = 7, Name = "Vendor" };
        _workContext.Setup(s => s.GetCurrentVendorAsync()).ReturnsAsync(_vendor);
        _localizationService.Setup(s => s.GetResourceAsync(It.IsAny<string>())).ReturnsAsync("saved");
        _customerActivityService.Setup(s => s.InsertActivityAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<BaseEntity>()))
            .ReturnsAsync(new ActivityLog());
        _discountService.Setup(s => s.InsertDiscountAsync(It.IsAny<Discount>())).Returns(Task.CompletedTask);
        _discountService.Setup(s => s.UpdateDiscountAsync(It.IsAny<Discount>())).Returns(Task.CompletedTask);
        _discountService.Setup(s => s.GetAllDiscountRequirementsAsync(It.IsAny<int>(), It.IsAny<bool>()))
            .ReturnsAsync(new List<DiscountRequirement>());
    }

    [Test]
    public async Task CreateKeepsAnOrderTotalDiscountForAStoreAdmin()
    {
        _workContext.Setup(s => s.GetCurrentVendorAsync()).ReturnsAsync((Vendor)null);
        Discount saved = null;
        _discountService.Setup(s => s.InsertDiscountAsync(It.IsAny<Discount>()))
            .Callback<Discount>(discount => saved = discount)
            .Returns(Task.CompletedTask);

        var result = await CreateController().Create(OrderTotalModel(), false);

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved.DiscountType, Is.EqualTo(DiscountType.AssignedToOrderTotal));
        Assert.That(saved.DiscountPercentage, Is.EqualTo(100m));
    }

    [Test]
    public async Task CreateForcesAVendorDiscountOntoThatVendorsProducts()
    {
        Discount saved = null;
        _discountService.Setup(s => s.InsertDiscountAsync(It.IsAny<Discount>()))
            .Callback<Discount>(discount => saved = discount)
            .Returns(Task.CompletedTask);

        var model = OrderTotalModel();
        model.VendorId = 0;

        var result = await CreateController().Create(model, false);

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved.DiscountType, Is.EqualTo(DiscountType.AssignedToSkus));
        Assert.That(saved.VendorId, Is.EqualTo(_vendor.Id));
        Assert.That(saved.DiscountPercentage, Is.EqualTo(100m));
    }

    [Test]
    public async Task EditDoesNotLetAVendorTurnTheirDiscountIntoAnOrderDiscount()
    {
        var existing = new Discount
        {
            Id = 6,
            Name = "Vendor sale",
            VendorId = _vendor.Id,
            DiscountType = DiscountType.AssignedToSkus
        };
        _discountService.Setup(s => s.GetDiscountByIdAsync(existing.Id)).ReturnsAsync(existing);

        Discount saved = null;
        _discountService.Setup(s => s.UpdateDiscountAsync(It.IsAny<Discount>()))
            .Callback<Discount>(discount => saved = discount)
            .Returns(Task.CompletedTask);

        var model = OrderTotalModel();
        model.Id = existing.Id;
        model.VendorId = null;

        var result = await CreateController().Edit(model, false);

        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved.DiscountType, Is.EqualTo(DiscountType.AssignedToSkus));
        Assert.That(saved.VendorId, Is.EqualTo(_vendor.Id));
    }

    [Test]
    public async Task RequirementDeleteDoesNotRemoveAnotherDiscountsRequirement()
    {
        var storeDiscount = new Discount { Id = 3, Name = "Staff", VendorId = null };
        _discountService.Setup(s => s.GetDiscountByIdAsync(storeDiscount.Id)).ReturnsAsync(storeDiscount);

        var result = await CreateController().GetDiscountRequirements(storeDiscount.Id, 8, null, null, true);

        Assert.That(result, Is.InstanceOf<JsonResult>());
        _discountService.Verify(s => s.DeleteDiscountRequirementAsync(It.IsAny<DiscountRequirement>(), It.IsAny<bool>()), Times.Never);
        _discountService.Verify(s => s.GetDiscountRequirementByIdAsync(It.IsAny<int>()), Times.Never);
    }

    [Test]
    public async Task ProductAddSkipsProductsTheVendorDoesNotOwn()
    {
        var discount = new Discount { Id = 4, VendorId = _vendor.Id, DiscountType = DiscountType.AssignedToSkus };
        var otherProduct = new Product { Id = 9, VendorId = 99, Name = "Other" };
        _discountService.Setup(s => s.GetDiscountByIdAsync(discount.Id)).ReturnsAsync(discount);
        _productService.Setup(s => s.GetProductsByIdsAsync(It.IsAny<int[]>()))
            .ReturnsAsync(new List<Product> { otherProduct });

        var result = await CreateController().ProductAddPopup(new AddProductToDiscountModel
        {
            DiscountId = discount.Id,
            SelectedProductIds = new List<int> { otherProduct.Id }
        });

        Assert.That(result, Is.InstanceOf<ViewResult>());
        _productService.Verify(s => s.InsertDiscountProductMappingAsync(It.IsAny<DiscountProductMapping>()), Times.Never);
    }

    [Test]
    public async Task ProductAddRejectsADiscountTheVendorDoesNotOwn()
    {
        var storeDiscount = new Discount { Id = 4, VendorId = null, DiscountType = DiscountType.AssignedToSkus };
        _discountService.Setup(s => s.GetDiscountByIdAsync(storeDiscount.Id)).ReturnsAsync(storeDiscount);

        var result = await CreateController().ProductAddPopup(new AddProductToDiscountModel
        {
            DiscountId = storeDiscount.Id,
            SelectedProductIds = new List<int> { 9 }
        });

        Assert.That(result, Is.InstanceOf<UnauthorizedResult>());
        _productService.Verify(s => s.GetProductsByIdsAsync(It.IsAny<int[]>()), Times.Never);
    }

    [Test]
    public async Task CategoryAddIsRejectedForAVendor()
    {
        var discount = new Discount { Id = 4, VendorId = _vendor.Id, DiscountType = DiscountType.AssignedToCategories };
        _discountService.Setup(s => s.GetDiscountByIdAsync(discount.Id)).ReturnsAsync(discount);

        var result = await CreateController().CategoryAddPopup(new AddCategoryToDiscountModel
        {
            DiscountId = discount.Id,
            SelectedCategoryIds = new List<int> { 1 }
        });

        Assert.That(result, Is.InstanceOf<UnauthorizedResult>());
        _categoryService.Verify(s => s.InsertDiscountCategoryMappingAsync(It.IsAny<DiscountCategoryMapping>()), Times.Never);
    }

    [Test]
    public async Task UsageHistoryDeleteDoesNotClearAnotherDiscountsLimit()
    {
        var discount = new Discount { Id = 3, VendorId = _vendor.Id };
        var history = new DiscountUsageHistory { Id = 15, DiscountId = 99 };
        _discountService.Setup(s => s.GetDiscountByIdAsync(discount.Id)).ReturnsAsync(discount);
        _discountService.Setup(s => s.GetDiscountUsageHistoryByIdAsync(history.Id)).ReturnsAsync(history);

        var result = await CreateController().UsageHistoryDelete(discount.Id, history.Id);

        Assert.That(result, Is.InstanceOf<NullJsonResult>());
        _discountService.Verify(s => s.DeleteDiscountUsageHistoryAsync(It.IsAny<DiscountUsageHistory>()), Times.Never);
    }

    private static DiscountModel OrderTotalModel()
    {
        return new DiscountModel
        {
            Name = "Everything free",
            DiscountTypeId = (int)DiscountType.AssignedToOrderTotal,
            UsePercentage = true,
            DiscountPercentage = 100m,
            IsActive = true
        };
    }

    private DiscountController CreateController()
    {
        return new TestDiscountController(
            new CatalogSettings(),
            _categoryService.Object,
            _customerActivityService.Object,
            null,
            null,
            _discountService.Object,
            _localizationService.Object,
            _manufacturerService.Object,
            _notificationService.Object,
            null,
            _productService.Object,
            _workContext.Object);
    }

    private sealed class TestDiscountController : DiscountController
    {
        public TestDiscountController(CatalogSettings catalogSettings,
            ICategoryService categoryService,
            ICustomerActivityService customerActivityService,
            IDiscountModelFactory discountModelFactory,
            IDiscountPluginManager discountPluginManager,
            IDiscountService discountService,
            ILocalizationService localizationService,
            IManufacturerService manufacturerService,
            INotificationService notificationService,
            IPermissionService permissionService,
            IProductService productService,
            IWorkContext workContext)
            : base(catalogSettings, categoryService, customerActivityService, discountModelFactory, discountPluginManager,
                discountService, localizationService, manufacturerService, notificationService, permissionService,
                productService, workContext)
        {
        }

        protected override IActionResult AccessDeniedView()
        {
            return new UnauthorizedResult();
        }
    }
}
