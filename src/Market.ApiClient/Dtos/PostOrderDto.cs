namespace Market.ApiClient.Dtos;

public class PostOrderDto
{
    public ushort AssetId { get; set; }

    public long QtyLots { get; set; }

    public decimal Price { get; set; }
}
