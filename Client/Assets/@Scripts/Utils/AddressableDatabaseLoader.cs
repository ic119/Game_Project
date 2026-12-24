using System;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Incheol.Utils
{
    /// <summary>
    /// 고정 Addressable 이름으로 데이터베이스 ScriptableObject를 로드하는 공용 함수.
    /// 매니저(ItemDatabaseManager, RemoteMonsterManager 등)가 자기 데이터베이스를 직접 읽을 때 쓴다.
    /// </summary>
    public static class AddressableDatabaseLoader
    {
        /// <summary>
        /// address의 TDatabase를 비동기로 로드하고 성공하면 onLoaded를 호출한다. 실패는 owner의 타입 이름으로 에러 로그만 남긴다.
        /// 로드가 끝나기 전에 owner가 파괴되면 아무것도 하지 않는다.
        /// </summary>
        public static void Load<TOwner, TDatabase>(TOwner owner, string address, Action<TDatabase> onLoaded)
            where TOwner : MonoBehaviour
            where TDatabase : ScriptableObject
        {
            AsyncOperationHandle<TDatabase> handle;

            try
            {
                handle = Addressables.LoadAssetAsync<TDatabase>(address);
            }
            catch (Exception exception)
            {
                DebugLogManager.GenerateErrorMessage<TOwner>($"{typeof(TDatabase).Name} 로드 실패(잘못된 Key) : {exception}");
                return;
            }

            handle.Completed += result =>
            {
                if (owner == null)
                {
                    return;
                }

                if (result.Status != AsyncOperationStatus.Succeeded || result.Result == null)
                {
                    DebugLogManager.GenerateErrorMessage<TOwner>($"{typeof(TDatabase).Name} 로드 실패(Status : {result.Status})");
                    return;
                }

                onLoaded(result.Result);
            };
        }
    }
}
