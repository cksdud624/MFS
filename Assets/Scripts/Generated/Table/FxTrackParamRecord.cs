using System.IO;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Generated.Table
{
	public partial class FxTrackParamRecord
	{
		private const string Key = "Assets/Generated/Table/FxTrackParam.bytes";
		private List<FxTrackParamData> datas = new();
		private Dictionary<string, FxTrackParamData> datasById = new();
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
					FxTrackParamData data = new (reader);
					datas.Add(data);
					datasById.Add(data.Id, data);
				}
			}
			InitCustomRecord();
		}
		public FxTrackParamData GetRecord(string id)
		{
			datasById.TryGetValue(id, out var record);
			return record;
		}
		public List<FxTrackParamData> GetAllRecord()
		{
			return datas;
		}
	}

	public class FxTrackParamData
	{
		public string Id {get; private set;}
		public string Track {get; private set;}
		public string Name {get; private set;}
		public float From {get; private set;}
		public float To {get; private set;}
		public string Curve {get; private set;}
		public string Pts {get; private set;}

		public FxTrackParamData(BinaryReader reader)
		{
			string[] tableDatas = reader.ReadString().Split('	');
			Id = tableDatas[0];
			Track = tableDatas[1];
			Name = tableDatas[2];
			From = float.TryParse(tableDatas[3], out float vFloat3) ? vFloat3 : 0f;
			To = float.TryParse(tableDatas[4], out float vFloat4) ? vFloat4 : 0f;
			Curve = tableDatas[5];
			Pts = tableDatas[6];
		}
	}
}
