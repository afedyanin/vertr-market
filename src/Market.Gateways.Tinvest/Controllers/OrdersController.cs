using Market.ApiClient.Dtos;
using Market.Core.Repositories;
using Market.Gateways.Tinvest.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Tinkoff.InvestApi;

namespace Market.Gateways.Tinvest.Controllers;

[Route("api/orders")]
[ApiController]
public class OrdersController : ControllerBase
{
    private readonly TinvestSettings _tinvestSettings;
    private readonly InvestApiClient _apiClient;

    private readonly IStaticDataProvider _staticDataProvider;


    public OrdersController(
        IStaticDataProvider staticDataProvider,
        IOptions<TinvestSettings> tinvestOptions,
        InvestApiClient apiClient)
    {
        _tinvestSettings = tinvestOptions.Value;
        _staticDataProvider = staticDataProvider;
        _apiClient = apiClient;
    }

    [HttpPost]
    public async Task<IActionResult> PostOrder(PostOrderDto dto)
    {
        var asset = _staticDataProvider.GetByAssetId(dto.AssetId);

        if (asset == null)
        {
            return BadRequest($"Asset with Id={dto.AssetId} is not found.");
        }

        if (dto.QtyLots == 0)
        {
            return BadRequest($"QtyLost must be non zero.");
        }

        if (dto.Price < decimal.Zero)
        {
            return BadRequest($"Price must be positive.");
        }

        var request = new Core.OrderProcessing.PostOrderRequest
        {
            Asset = asset,
            Price = dto.Price,
            QtyLots = dto.QtyLots,
            RequestId = Guid.NewGuid(),
            StrategyId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow,
        };

        var postOrderRequest = PostOrderFactory.CreatePostOrder(_tinvestSettings.AccountId, request);
        var response = await _apiClient.Orders.PostOrderAsync(postOrderRequest);

        return Ok(response);
    }
}
