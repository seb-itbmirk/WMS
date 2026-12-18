using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Services;

public class WarehouseProcessService
{
	private readonly WmsDbContext _context;

	public WarehouseProcessService(WmsDbContext context)
	{
		_context = context;
	}

	public async Task<bool> WarehouseSupportsProcessAsync(
		long warehouseId,
		string processCode)
	{
		if (warehouseId <= 0 ||
			string.IsNullOrWhiteSpace(processCode))
		{
			return false;
		}

		var normalizedCode = processCode.Trim();

		return await _context.WarehouseProcessAssignments
			.AsNoTracking()
			.AnyAsync(a =>
				a.WarehouseId == warehouseId &&
				a.Process.IsActive &&
				a.Process.ProcessCode == normalizedCode);
	}

	public async Task<List<string>> GetEnabledProcessCodesAsync(
		long warehouseId)
	{
		if (warehouseId <= 0)
			return new List<string>();

		return await _context.WarehouseProcessAssignments
			.AsNoTracking()
			.Where(a =>
				a.WarehouseId == warehouseId &&
				a.Process.IsActive)
			.Select(a => a.Process.ProcessCode)
			.ToListAsync();
	}
}