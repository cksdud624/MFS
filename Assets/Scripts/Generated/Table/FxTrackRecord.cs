using System.IO;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Generated.Table
{
	public partial class FxTrackRecord
	{
		private const string Key = "Assets/Generated/Table/FxTrack.bytes";
		private List<FxTrackData> datas = new();
		private Dictionary<string, FxTrackData> datasById = new();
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
					FxTrackData data = new (reader);
					datas.Add(data);
					datasById.Add(data.Id, data);
				}
			}
			InitCustomRecord();
		}
		public FxTrackData GetRecord(string id)
		{
			datasById.TryGetValue(id, out var record);
			return record;
		}
		public List<FxTrackData> GetAllRecord()
		{
			return datas;
		}
	}

	public class FxTrackData
	{
		public string Id {get; private set;}
		public string Card {get; private set;}
		public string Type {get; private set;}
		public string Name {get; private set;}
		public bool On {get; private set;}
		public int At {get; private set;}
		public int Frames {get; private set;}
		public string Prefab {get; private set;}
		public string Anim {get; private set;}
		public string Anchor {get; private set;}
		public float X {get; private set;}
		public float Y {get; private set;}
		public float Rot {get; private set;}
		public float Scale {get; private set;}
		public float Speed {get; private set;}
		public bool Flip {get; private set;}
		public bool Follow {get; private set;}
		public string Blend {get; private set;}
		public string Pivot {get; private set;}
		public bool Loop {get; private set;}
		public float Alpha {get; private set;}
		public string Color {get; private set;}
		public float Power {get; private set;}
		public string Curve {get; private set;}
		public string Dir {get; private set;}
		public float Freq {get; private set;}
		public string Who {get; private set;}
		public string Pts {get; private set;}
		public int Seed {get; private set;}
		public int Count {get; private set;}
		public int Gap {get; private set;}
		public int Jat {get; private set;}
		public float Jx {get; private set;}
		public float Jy {get; private set;}
		public float Jrot {get; private set;}
		public float Jscale {get; private set;}
		public string Aim {get; private set;}
		public float Mx {get; private set;}
		public float My {get; private set;}
		public string Mease {get; private set;}
		public string To {get; private set;}
		public int FadeIn {get; private set;}
		public int FadeOut {get; private set;}
		public string Color2 {get; private set;}
		public int Life {get; private set;}
		public float Radius {get; private set;}
		public float Width {get; private set;}
		public float Sat {get; private set;}
		public float Invert {get; private set;}
		public int Cols {get; private set;}
		public int Rows {get; private set;}
		public float Spin {get; private set;}
		public float Grav {get; private set;}
		public float Shrink {get; private set;}

		public FxTrackData(BinaryReader reader)
		{
			string[] tableDatas = reader.ReadString().Split('	');
			Id = tableDatas[0];
			Card = tableDatas[1];
			Type = tableDatas[2];
			Name = tableDatas[3];
			On = bool.TryParse(tableDatas[4], out bool vBool4) ? vBool4 : false;
			At = int.TryParse(tableDatas[5], out int vInt5) ? vInt5 : 0;
			Frames = int.TryParse(tableDatas[6], out int vInt6) ? vInt6 : 0;
			Prefab = tableDatas[7];
			Anim = tableDatas[8];
			Anchor = tableDatas[9];
			X = float.TryParse(tableDatas[10], out float vFloat10) ? vFloat10 : 0f;
			Y = float.TryParse(tableDatas[11], out float vFloat11) ? vFloat11 : 0f;
			Rot = float.TryParse(tableDatas[12], out float vFloat12) ? vFloat12 : 0f;
			Scale = float.TryParse(tableDatas[13], out float vFloat13) ? vFloat13 : 0f;
			Speed = float.TryParse(tableDatas[14], out float vFloat14) ? vFloat14 : 0f;
			Flip = bool.TryParse(tableDatas[15], out bool vBool15) ? vBool15 : false;
			Follow = bool.TryParse(tableDatas[16], out bool vBool16) ? vBool16 : false;
			Blend = tableDatas[17];
			Pivot = tableDatas[18];
			Loop = bool.TryParse(tableDatas[19], out bool vBool19) ? vBool19 : false;
			Alpha = float.TryParse(tableDatas[20], out float vFloat20) ? vFloat20 : 0f;
			Color = tableDatas[21];
			Power = float.TryParse(tableDatas[22], out float vFloat22) ? vFloat22 : 0f;
			Curve = tableDatas[23];
			Dir = tableDatas[24];
			Freq = float.TryParse(tableDatas[25], out float vFloat25) ? vFloat25 : 0f;
			Who = tableDatas[26];
			Pts = tableDatas[27];
			Seed = int.TryParse(tableDatas[28], out int vInt28) ? vInt28 : 0;
			Count = int.TryParse(tableDatas[29], out int vInt29) ? vInt29 : 0;
			Gap = int.TryParse(tableDatas[30], out int vInt30) ? vInt30 : 0;
			Jat = int.TryParse(tableDatas[31], out int vInt31) ? vInt31 : 0;
			Jx = float.TryParse(tableDatas[32], out float vFloat32) ? vFloat32 : 0f;
			Jy = float.TryParse(tableDatas[33], out float vFloat33) ? vFloat33 : 0f;
			Jrot = float.TryParse(tableDatas[34], out float vFloat34) ? vFloat34 : 0f;
			Jscale = float.TryParse(tableDatas[35], out float vFloat35) ? vFloat35 : 0f;
			Aim = tableDatas[36];
			Mx = float.TryParse(tableDatas[37], out float vFloat37) ? vFloat37 : 0f;
			My = float.TryParse(tableDatas[38], out float vFloat38) ? vFloat38 : 0f;
			Mease = tableDatas[39];
			To = tableDatas[40];
			FadeIn = int.TryParse(tableDatas[41], out int vInt41) ? vInt41 : 0;
			FadeOut = int.TryParse(tableDatas[42], out int vInt42) ? vInt42 : 0;
			Color2 = tableDatas[43];
			Life = int.TryParse(tableDatas[44], out int vInt44) ? vInt44 : 0;
			Radius = float.TryParse(tableDatas[45], out float vFloat45) ? vFloat45 : 0f;
			Width = float.TryParse(tableDatas[46], out float vFloat46) ? vFloat46 : 0f;
			Sat = float.TryParse(tableDatas[47], out float vFloat47) ? vFloat47 : 0f;
			Invert = float.TryParse(tableDatas[48], out float vFloat48) ? vFloat48 : 0f;
			Cols = int.TryParse(tableDatas[49], out int vInt49) ? vInt49 : 0;
			Rows = int.TryParse(tableDatas[50], out int vInt50) ? vInt50 : 0;
			Spin = float.TryParse(tableDatas[51], out float vFloat51) ? vFloat51 : 0f;
			Grav = float.TryParse(tableDatas[52], out float vFloat52) ? vFloat52 : 0f;
			Shrink = float.TryParse(tableDatas[53], out float vFloat53) ? vFloat53 : 0f;
		}
	}
}
