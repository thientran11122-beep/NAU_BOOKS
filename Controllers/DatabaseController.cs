
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Controllers
{
    public class DatabaseController : Controller
    {
        private readonly MongoDbService _mongoDb;

        public DatabaseController(MongoDbService mongoDb)
        {
            _mongoDb = mongoDb;
        }

        [HttpGet("/database")]
        public async Task<IActionResult> Index()
        {
            bool connected = await _mongoDb.CheckConnectionAsync();

            if (!connected)
            {
                return StatusCode(503, "MongoDB connection failed!");
            }

            return Content(
                "NAU BOOKS - MongoDB database is reachable."
            );
        }
    }
}
