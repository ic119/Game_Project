using GameServer.Items;
using GameServer.Logging;
using Microsoft.Extensions.Logging;

namespace GameServer.Shops
{
    // Shops/Shops.json을 부팅 시 한 번 읽는다. ItemCatalog를 먼저 읽어야 한다. 잘못된 정의는 부팅에서 바로 실패시킨다.
    public static class ShopCatalog
    {
        private static readonly ILogger Log = GameLog.For("GameServer.Shops.ShopCatalog");

        private static ShopTable? _current;

        public static ShopTable Current
            => _current ?? throw new InvalidOperationException("ShopCatalog.EnsureLoaded가 호출되지 않았습니다.");

        public static void EnsureLoaded()
        {
            if (_current is not null)
                return;

            string path = Path.Combine(AppContext.BaseDirectory, "Shops", "Shops.json");
            if (!File.Exists(path))
                throw new InvalidOperationException($"상점 정의 파일이 없습니다: {path}");

            try
            {
                _current = ShopTable.Parse(File.ReadAllText(path), ItemCatalog.All);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"상점 정의 파일 로드 실패 : {path}", exception);
            }

            Log.LogInformation("상점 정의 로드 완료 : {Count}곳", _current.ShopIds.Count());
        }
    }
}
