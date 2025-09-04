using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Mvc;
using check_Invest.Models;
using check_Invest.Services;

namespace check_Invest.Controllers
{
    public class StockController : Controller
    {
        private readonly StockService _service = new StockService();

        // หน้าแสดง view
        public ActionResult Index()
        {
            return View();
        }

        // API สำหรับ ajax ดึงข้อมูล วิเคราะห์หุ้น
        public async Task<ActionResult> GetStocks(string search = "", string filter = "")
        {
            var stocks = _service.LoadStocks();

            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToUpper();
                stocks = stocks.Where(s =>
                    s.Symbol.ToUpper().Contains(search) ||
                    s.Name.Contains(search) 
                ).ToList();
            }
            else
            {
                stocks = stocks.Take(30).ToList(); // ลดจำนวนดึงข้อมูลเยอะเกินไป
            }
            stocks = stocks.Take(50).ToList();
            var analyzedList = new List<Stock>();
            foreach (var stock in stocks)
            {
                await _service.AnalyzeStock(stock);
                analyzedList.Add(stock);
            }

            // กรองตาม filter
            if (!string.IsNullOrEmpty(filter))
            {
                analyzedList = analyzedList.Where(s => s.Status == filter).ToList();
            }

            // เรียง: ควรซื้อ > ถือ > อย่าเพิ่งซื้อ > ขาย
            var order = new Dictionary<string, int>
            {
                ["ควรซื้อ"] = 1,
                ["ถือ"] = 2,
                ["อย่าเพิ่งซื้อ"] = 3,
                ["ขาย"] = 4
            };

            analyzedList = analyzedList.OrderBy(s => order.ContainsKey(s.Status) ? order[s.Status] : 5)
                                       .Take(50)
                                       .ToList();

            return Json(analyzedList, JsonRequestBehavior.AllowGet);
        }

    }
}
