using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace InGame.World
{
    /// <summary>
    /// 젖은 바닥(물웅덩이) 반사 카메라. 메인 카메라를 바닥 높이 기준으로 위아래 뒤집은 자리에서 같은 화각으로 따라가며 반사 그림을 찍는다.
    ///  · 화면 카메라와 위치 · 화각 · 원근이 늘 맞으므로 발끝과 반사의 발끝이 붙고, 카메라가 움직이면 반사도 같이 움직이고, 배경의 깊이감(시차)도 그대로 비친다
    ///  · 찍은 그림은 화면 크기의 텍스처에 담아 전역(_WetFloorReflectionTex)으로 넘긴다. 웅덩이(MFS/Wet Floor Puddle 셰이더)는 자기 화면 자리를 위아래 뒤집어 읽는다
    ///  · 반사를 찍는 동안 웅덩이 자신은 숨긴다 (자기 자신이 비치지 않게). 화면에 보이는 웅덩이가 없으면 찍지 않는다
    /// 바닥 높이는 부모(Reflection Cameras) 기준 planeLocalY다
    /// </summary>
    [DefaultExecutionOrder(10000)]
    [RequireComponent(typeof(Camera))]
    public class WetFloorReflectionCamera : MonoBehaviour
    {
        #region Fields
        private const string PuddleShaderName = "MFS/Wet Floor Puddle";
        private static readonly int ReflectionTextureId = Shader.PropertyToID("_WetFloorReflectionTex");
        private static readonly int PlaneYId = Shader.PropertyToID("_WetFloorPlaneY");

        //반사면(바닥이 캐릭터 발과 닿는 높이). 부모 기준 높이(칸)
        [SerializeField] private float _planeLocalY = -4.064f;
        //반사 그림 해상도 배율 (화면 크기 기준)
        [SerializeField] private float _resolutionScale = 1f;

        private Camera _camera;
        private RenderTexture _texture;
        private readonly List<Renderer> _puddles = new();
        private readonly List<bool> _puddleStates = new();
        #endregion

        #region LifeCycle
        private void Awake()
        {
            _camera = GetComponent<Camera>();
            FindPuddles();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += HandleBeginCamera;
            RenderPipelineManager.endCameraRendering += HandleEndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= HandleBeginCamera;
            RenderPipelineManager.endCameraRendering -= HandleEndCamera;
            ReleaseTexture();
        }

        private void LateUpdate()
        {
            var main = Camera.main;
            if (main == null || main == _camera) return;

            //보이는 웅덩이가 없으면 찍지 않는다 (옆 Zone에 있을 때 등)
            bool visible = false;
            foreach (var puddle in _puddles)
                if (puddle != null && puddle.enabled && puddle.isVisible) { visible = true; break; }
            _camera.enabled = visible;
            if (!visible) return;

            EnsureTexture(main);
            float planeY = PlaneY;

            //메인 카메라를 반사면 기준으로 뒤집은 자리 · 방향. 그림은 웅덩이 셰이더가 위아래 뒤집어 읽는다
            var mainTransform = main.transform;
            var position = mainTransform.position;
            transform.position = new Vector3(position.x, 2f * planeY - position.y, position.z);
            var forward = mainTransform.forward;
            forward.y = -forward.y;
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

            _camera.orthographic = main.orthographic;
            _camera.orthographicSize = main.orthographicSize;
            _camera.fieldOfView = main.fieldOfView;
            _camera.nearClipPlane = main.nearClipPlane;
            _camera.farClipPlane = main.farClipPlane;
            _camera.aspect = main.aspect;
            _camera.depth = main.depth - 1f;

            Shader.SetGlobalTexture(ReflectionTextureId, _texture);
            Shader.SetGlobalFloat(PlaneYId, planeY);
        }
        #endregion

        #region Private
        private float PlaneY => transform.parent != null ? transform.parent.position.y + _planeLocalY : _planeLocalY;

        //같은 Zone 안에서 웅덩이 셰이더를 쓰는 그림을 찾는다
        private void FindPuddles()
        {
            _puddles.Clear();
            var root = transform.parent != null && transform.parent.parent != null ? transform.parent.parent : transform.root;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material != null && material.shader != null && material.shader.name == PuddleShaderName)
                    _puddles.Add(renderer);
            }
        }

        private void EnsureTexture(Camera main)
        {
            int width = Mathf.Max(64, Mathf.RoundToInt(main.pixelWidth * _resolutionScale));
            int height = Mathf.Max(64, Mathf.RoundToInt(main.pixelHeight * _resolutionScale));
            if (_texture != null && _texture.width == width && _texture.height == height) return;
            ReleaseTexture();
            _texture = new RenderTexture(width, height, 24) { name = "WetFloorReflection" };
            _texture.Create();
            _camera.targetTexture = _texture;
        }

        private void ReleaseTexture()
        {
            if (_texture == null) return;
            if (_camera != null && _camera.targetTexture == _texture) _camera.targetTexture = null;
            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }

        //반사를 찍는 동안 웅덩이를 숨긴다
        private void HandleBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            _puddleStates.Clear();
            foreach (var puddle in _puddles)
            {
                _puddleStates.Add(puddle != null && puddle.enabled);
                if (puddle != null) puddle.enabled = false;
            }
        }

        private void HandleEndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            for (int i = 0; i < _puddles.Count && i < _puddleStates.Count; i++)
                if (_puddles[i] != null) _puddles[i].enabled = _puddleStates[i];
        }
        #endregion
    }
}
