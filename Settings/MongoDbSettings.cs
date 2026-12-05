namespace NAU_BOOKS.Web.Settings
{
    public class MongoDbSettings
    {
        public string ConnectionString { get; set; } =
            "mongodb://127.0.0.1:27017";

        public string DatabaseName { get; set; } =
            "nau_books";
    }
}