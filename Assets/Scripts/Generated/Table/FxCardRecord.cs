using System.IO;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Generated.Table
{
	public partial class FxCardRecord
	{
		private const string Key = "Assets/Generated/Table/FxCard.bytes";
		private List<FxCardData> datas = new();
		private Dictionary<string, FxCardData> datasById = new();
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
					FxCardData data = new (reader);
					datas.Add(data);
					datasById.Add(data.Id, data);
				}
			}
			InitCustomRecord();
		}
		public FxCardData GetRecord(string id)
		{
			datasById.TryGetValue(id, out var record);
			return record;
		}
		public List<FxCardData> GetAllRecord()
		{
			return datas;
		}
	}

	public class FxCardData
	{
		public string Id {get; private set;}
		public string Name {get; private set;}
		public int Fps {get; private set;}
		public int Length {get; private set;}
		public string Preview {get; private set;}
		public bool Preset {get; private set;}

		public FxCardData(BinaryReader reader)
		{
			string[] tableDatas = reader.ReadString().Split('	');
			Id = tableDatas[0];
			Name = tableDatas[1];
			Fps = int.TryParse(tableDatas[2], out int vInt2) ? vInt2 : 0;
			Length = int.TryParse(tableDatas[3], out int vInt3) ? vInt3 : 0;
			Preview = tableDatas[4];
			Preset = bool.TryParse(tableDatas[5], out bool vBool5) ? vBool5 : false;
		}
	}
}
