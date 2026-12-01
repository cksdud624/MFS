using System.IO;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Generated.Table
{
	public partial class FxTweakRecord
	{
		private const string Key = "Assets/Generated/Table/FxTweak.bytes";
		private List<FxTweakData> datas = new();
		private Dictionary<string, FxTweakData> datasById = new();
		partial void InitCustomRecord();
		public async UniTask Init()
		{
			var asset = await Addressables.LoadAssetAsync<TextAsset>(Key).ToUniTask();
			if(asset == null)
				throw new System.OperationCanceledException($"Load failed: {Key}");
			using (MemoryStream ms = new MemoryStream(asset.bytes))
			using (BinaryReader reader = new BinaryReader(ms))
			{
				while (reader.BaseStream.Position < reader.BaseStream.Length)
				{
					FxTweakData data = new (reader);
					datas.Add(data);
					datasById.Add(data.Id, data);
				}
			}
			InitCustomRecord();
		}
		public FxTweakData GetRecord(string id)
		{
			datasById.TryGetValue(id, out var record);
			return record;
		}
		public List<FxTweakData> GetAllRecord()
		{
			return datas;
		}
	}

	public class FxTweakData
	{
		public string Id {get; private set;}
		public string Prefab {get; private set;}
		public string Path {get; private set;}
		public float Size {get; private set;}
		public float Speed {get; private set;}
		public float Life {get; private set;}
		public float Count {get; private set;}
		public float Glow {get; private set;}
		public float Gravity {get; private set;}
		public string Color {get; private set;}

		public FxTweakData(BinaryReader reader)
		{
			string[] tableDatas = reader.ReadString().Split('	');
			Id = tableDatas[0];
			Prefab = tableDatas[1];
			Path = tableDatas[2];
			Size = float.TryParse(tableDatas[3], out float vFloat3) ? vFloat3 : 0f;
			Speed = float.TryParse(tableDatas[4], out float vFloat4) ? vFloat4 : 0f;
			Life = float.TryParse(tableDatas[5], out float vFloat5) ? vFloat5 : 0f;
			Count = float.TryParse(tableDatas[6], out float vFloat6) ? vFloat6 : 0f;
			Glow = float.TryParse(tableDatas[7], out float vFloat7) ? vFloat7 : 0f;
			Gravity = float.TryParse(tableDatas[8], out float vFloat8) ? vFloat8 : 0f;
			Color = tableDatas[9];
		}
	}
}
