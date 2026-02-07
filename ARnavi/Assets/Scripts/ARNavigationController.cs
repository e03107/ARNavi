using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using System.Collections;
using System.Collections.Generic;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

/// <summary>
/// AR Foundation (XREAL SDK 3.x) 対応版ナビゲーションコントローラー
/// </summary>
public class ARNavigationController : MonoBehaviour
{
    public enum NavigationState
    {
        Initializing,   // Plane検出待機中
        Calibrating,    // 方位キャリブレーション待機中
        Navigating      // 運用中
    }

    [Header("AR Foundation Settings")]
    [SerializeField] private ARPlaneManager _planeManager;
    [SerializeField] private ARRaycastManager _raycastManager;
    [SerializeField] private Camera _centerCamera; // Changed from Transform to Camera

    [Header("Navigation Settings")]
    [SerializeField] private LineRenderer _navigationLine;
    [SerializeField] private float _pathUpdateInterval = 0.5f;
    [SerializeField] private float _minPathLengthMeters = 3.0f;
    [SerializeField] private float _maxPathLengthMeters = 30.0f;
    [SerializeField] private float _virtualFloorY = -1.5f; // デフォルト高さ（未検出時用）
    [SerializeField] private float _planeDetectionTimeout = 8.0f;
    [SerializeField] private float _fallbackFloorOffset = 1.6f;
    [SerializeField] private bool _autoStartNavigation = true;
    [SerializeField] private float _autoStartDelay = 2.0f;
    [SerializeField] private bool _allowVisualFallbackWithoutGps = true;
    [SerializeField] private float _fallbackPathLengthMeters = 5.0f;

    [Header("GPS Settings")]
    [SerializeField] private double _destinationLatitude = 35.681236;
    [SerializeField] private double _destinationLongitude = 139.767125;

    // 状態管理
    private NavigationState _currentState = NavigationState.Initializing;
    private bool _hasDetectedFloor = false;
    private float _headingBias = 0f;

    // GPS原点
    private double _originLat;
    private double _originLon;
    private double _currentLat;
    private double _currentLon;
    private bool _gpsReady = false;
    private bool _permissionsGranted = true;
    private float _initializationStartTime;
    private float _lastPathUpdateTime = float.NegativeInfinity;
    private float _calibrationStartTime = -1f;

    // キャッシュドRaycast結果
    private static readonly List<ARRaycastHit> s_Hits = new List<ARRaycastHit>();

    private UnityEngine.UI.Text _debugText;
    private int _frameCount = 0;

    private void Awake()
    {
        // アプリがバックグラウンドでも動作するように強制
        Application.runInBackground = true;
        // XREALは60fps固定が推奨される
        Application.targetFrameRate = 60;
    }

    private void Start()
    {
        // デバッグUIの構築
        CreateDebugUI();
        Debug.Log("ARNavigationController Started");

        if (_centerCamera == null)
        {
            _centerCamera = Camera.main;
            if (_centerCamera == null)
            {
                Debug.LogError("Main Camera not found!");
                UpdateDebugText("Error: Main Camera not found!");
            }
        }

        // XREAL / AR Foundation 用のカメラ設定強制
        if (_centerCamera != null)
        {
            _centerCamera.clearFlags = CameraClearFlags.SolidColor;
            _centerCamera.backgroundColor = new Color(0, 0, 0, 0); // 透明な黒でないとパススルーが見えない場合がある
            _centerCamera.allowHDR = false;
            _centerCamera.allowMSAA = false;
            
            var cameraData = _centerCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (cameraData != null)
            {
                cameraData.renderPostProcessing = false;
                cameraData.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
            }
        }

        if (_navigationLine == null)
        {
            _navigationLine = FindObjectOfType<LineRenderer>();
        }

        if (_navigationLine == null)
        {
            Debug.LogError("Navigation line is not set. ARNavigationController is disabled.");
            enabled = false;
            return;
        }

        _navigationLine.positionCount = 0;
        _navigationLine.enabled = false;
        _initializationStartTime = Time.time;

        StartCoroutine(StartLocationService());
        
        // 初期状態ではPlaneDetectionを有効化
        if (_planeManager != null)
        {
            _planeManager.enabled = true;
            // 検出モードを水平面のみに設定（XREAL SDKのサポート状況に依存するが、設定推奨）
            _planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
        }
    }

    private void CreateDebugUI()
    {
        var canvasGO = new GameObject("DebugCanvas");
        // Canvas is in UnityEngine namespace, NOT UnityEngine.UI
        var canvas = canvasGO.AddComponent<Canvas>(); 
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<UnityEngine.UI.CanvasScaler>();
        canvasGO.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        var textGO = new GameObject("StatusText");
        textGO.transform.SetParent(canvasGO.transform, false);
        _debugText = textGO.AddComponent<UnityEngine.UI.Text>();
        
        // フォント設定 (Arialは標準で含まれる)
        _debugText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        _debugText.fontSize = 40;
        _debugText.color = Color.white;
        _debugText.alignment = TextAnchor.UpperLeft;
        
        var rect = _debugText.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(20, 20);
        rect.offsetMax = new Vector2(-20, -20);
        
        _debugText.text = "Initializing Debug UI...";
    }

    private void UpdateDebugText(string overrideMsg = null)
    {
        if (_debugText == null) return;

        if (overrideMsg != null)
        {
            _debugText.text = overrideMsg;
            return;
        }

        string msg = $"Frame: {_frameCount}\n";
        msg += $"State: {_currentState}\n";
        msg += $"GPS: {Input.location.status}\n";
        if (Input.location.status == LocationServiceStatus.Running)
        {
             msg += $"Lat/Lon: {Input.location.lastData.latitude:F4},{Input.location.lastData.longitude:F4}\n";
        }
        
        float currentHmdY = _centerCamera != null ? _centerCamera.transform.eulerAngles.y : 0f;
        // 推定方位（キャリブレーション後有効）
        float estimatedHeading = (currentHmdY + _headingBias + 360f) % 360f;

        msg += $"Phone Comp: {Input.compass.trueHeading:F1}\n"; 
        msg += $"Glass Yaw: {currentHmdY:F1}\n";
        msg += $"Est. Heading: {estimatedHeading:F1}\n"; // これが「グラスの向き」として機能する
        
        if (_planeManager != null)
        {
            msg += $"Planes: {_planeManager.trackables.count}\n";
        }

        _debugText.text = msg;
    }

    private void Update()
    {
        _frameCount++;
        if (_debugText != null && _frameCount % 30 == 0) // 0.5秒ごとに更新
        {
            UpdateDebugText();
        }

        switch (_currentState)
        {
            case NavigationState.Initializing:
                HandleInitialization();
                break;
            case NavigationState.Calibrating:
                HandleCalibrationInput();
                break;
            case NavigationState.Navigating:
                HandleNavigation();
                break;
        }
    }

    private void HandleInitialization()
    {
        if (_centerCamera == null)
        {
            return;
        }

        if (_raycastManager != null)
        {
            Ray ray = new Ray(_centerCamera.transform.position, _centerCamera.transform.forward);
            if (_raycastManager.Raycast(ray, s_Hits, TrackableType.PlaneWithinPolygon))
            {
                Pose hitPose = s_Hits[0].pose;
                _virtualFloorY = hitPose.position.y;
                _hasDetectedFloor = true;
                DisablePlaneDetection();
                Debug.Log($"Floor Detected at Y={_virtualFloorY}. Moving to Calibration.");
                _calibrationStartTime = Time.time;
                _currentState = NavigationState.Calibrating;
                return;
            }
        }

        if (Time.time - _initializationStartTime >= _planeDetectionTimeout)
        {
            _virtualFloorY = _centerCamera.transform.position.y - _fallbackFloorOffset;
            _hasDetectedFloor = true;
            DisablePlaneDetection();
            Debug.LogWarning($"Plane not detected in {_planeDetectionTimeout}s. Fallback floor Y={_virtualFloorY}.");
            _calibrationStartTime = Time.time;
            _currentState = NavigationState.Calibrating;
        }
    }

    private void DisablePlaneDetection()
    {
        if (_planeManager != null)
        {
            _planeManager.enabled = false;
            foreach (var plane in _planeManager.trackables)
            {
                plane.gameObject.SetActive(false);
            }
        }
    }

    private void HandleCalibrationInput()
    {
        if (!_gpsReady && !_allowVisualFallbackWithoutGps)
        {
            return;
        }

        bool hasInput = Input.GetMouseButtonDown(0) ||
                        (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began);
        bool shouldAutoStart = _autoStartNavigation &&
                               _calibrationStartTime >= 0f &&
                               (Time.time - _calibrationStartTime) >= _autoStartDelay;

        if (hasInput || shouldAutoStart)
        {
            if (PerformCalibration())
            {
                _navigationLine.enabled = true;
                _currentState = NavigationState.Navigating;
                Debug.Log("Calibration Complete. Starting Navigation.");
            }
        }
    }

    private bool PerformCalibration()
    {
        if (_centerCamera == null)
        {
            return false;
        }
        
        // GPS/コンパスが未準備でも、強制的にリセットは可能にする（デバッグ用）
        float compassHeading = Input.compass.enabled ? Input.compass.trueHeading : 0f;
        float hmdYaw = _centerCamera.transform.eulerAngles.y;

        // コンパスの値を使って、Unity空間の「北」を定める
        // 前提: ユーザーは「スマホと同じ向き」を向いてタップしている
        // Heading(Real) = UnityYaw + Bias
        // Bias = Heading - UnityYaw
        _headingBias = Mathf.DeltaAngle(hmdYaw, compassHeading);
        
        Debug.Log($"Calibration Done. Compass:{compassHeading}, HMD:{hmdYaw}, Bias:{_headingBias}");
        return true;
    }

    private void HandleNavigation()
    {
        UpdatePathRender();
    }

    private void UpdatePathRender()
    {
        if (_centerCamera == null || _navigationLine == null)
        {
            return;
        }

        if (Time.time - _lastPathUpdateTime < _pathUpdateInterval)
        {
            return;
        }
        _lastPathUpdateTime = Time.time;

        if (_gpsReady)
        {
            UpdateCurrentLocationFromService();
        }

        Vector3 userPos = _centerCamera.transform.position;
        Vector3 startNode = userPos;
        startNode.y = _virtualFloorY + 0.05f; // 仮想床 + オフセット

        if (!_gpsReady)
        {
            if (!_allowVisualFallbackWithoutGps)
            {
                return;
            }

            Vector3 forward = _centerCamera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = Vector3.forward;
            }
            forward.Normalize();

            float fallbackLength = Mathf.Max(_minPathLengthMeters, _fallbackPathLengthMeters);
            Vector3 fallbackEndNode = startNode + forward * fallbackLength;
            fallbackEndNode.y = _virtualFloorY + 0.05f;

            _navigationLine.positionCount = 2;
            _navigationLine.SetPosition(0, startNode);
            _navigationLine.SetPosition(1, fallbackEndNode);
            if (!_navigationLine.enabled)
            {
                _navigationLine.enabled = true;
            }
            return;
        }

        // 現在地も更新する場合、Input.location.lastData から取得して CalculateBearing を再実行する
        float currentBearing = CalculateBearing((float)_currentLat, (float)_currentLon, (float)_destinationLatitude, (float)_destinationLongitude);
        float targetUnityYaw = currentBearing - _headingBias;

        Vector3 direction = Quaternion.Euler(0, targetUnityYaw, 0) * Vector3.forward;
        float distanceToDest = Mathf.Clamp(
            CalculateDistanceMeters((float)_currentLat, (float)_currentLon, (float)_destinationLatitude, (float)_destinationLongitude),
            _minPathLengthMeters,
            _maxPathLengthMeters);

        Vector3 endNode = startNode + direction * distanceToDest;
        endNode.y = _virtualFloorY + 0.05f;

        _navigationLine.positionCount = 2;
        _navigationLine.SetPosition(0, startNode);
        _navigationLine.SetPosition(1, endNode);
    }

    private IEnumerator StartLocationService()
    {
        yield return RequestAndroidPermissions();
        if (!_permissionsGranted)
        {
            Debug.LogError("Permissions not granted.");
            UpdateDebugText("Error: Permissions denied");
            yield break;
        }

        if (!Input.location.isEnabledByUser)
        {
            Debug.LogError("Location service is disabled on device settings.");
            UpdateDebugText("Error: GPS disabled setting");
            // yield break; // 実機によってはここがfalseでも動く場合があるため、続行させてみる（あるいはユーザーに通知）
        }

        // コンパスを有効化
        Input.compass.enabled = true;

        // 位置情報の更新開始 (精度1m, 更新距離1m)
        Input.location.Start(1f, 1f);
        
        int maxWait = 20;
        while (Input.location.status == LocationServiceStatus.Initializing && maxWait > 0)
        {
            yield return new WaitForSeconds(1);
            maxWait--;
        }

        if (Input.location.status == LocationServiceStatus.Running)
        {
            _originLat = Input.location.lastData.latitude;
            _originLon = Input.location.lastData.longitude;
            _currentLat = _originLat;
            _currentLon = _originLon;
            _gpsReady = true;
            Debug.Log($"Location service ready. Lat:{_currentLat}, Lon:{_currentLon}");
            UpdateDebugText($"GPS Ready: {_currentLat:F4}, {_currentLon:F4}");
        }
        else
        {
            Debug.LogError($"Location service failed. status={Input.location.status}");
            UpdateDebugText($"Error: GPS failed status={Input.location.status}");
        }
    }

    private IEnumerator RequestAndroidPermissions()
    {
#if UNITY_ANDROID
        string[] requiredPermissions =
        {
            Permission.Camera,
            Permission.FineLocation
        };

        foreach (string permission in requiredPermissions)
        {
            if (Permission.HasUserAuthorizedPermission(permission))
            {
                continue;
            }

            Permission.RequestUserPermission(permission);

            float waitStart = Time.realtimeSinceStartup;
            while (!Permission.HasUserAuthorizedPermission(permission) &&
                   Time.realtimeSinceStartup - waitStart < 10.0f)
            {
                yield return null;
            }

            if (!Permission.HasUserAuthorizedPermission(permission))
            {
                _permissionsGranted = false;
                Debug.LogError($"Permission denied: {permission}");
                yield break;
            }
        }
#endif
        yield break;
    }

    private void UpdateCurrentLocationFromService()
    {
        if (Input.location.status != LocationServiceStatus.Running)
        {
            return;
        }

        LocationInfo data = Input.location.lastData;
        if (data.timestamp <= 0.0f)
        {
            return;
        }

        _currentLat = data.latitude;
        _currentLon = data.longitude;
    }

    public void SetDestination(double latitude, double longitude)
    {
        if (!IsValidCoordinate(latitude, longitude))
        {
            Debug.LogWarning($"Invalid destination ignored. lat={latitude}, lon={longitude}");
            return;
        }

        _destinationLatitude = latitude;
        _destinationLongitude = longitude;
    }

    private static bool IsValidCoordinate(double latitude, double longitude)
    {
        return latitude >= -90.0 && latitude <= 90.0 &&
               longitude >= -180.0 && longitude <= 180.0;
    }

    private static float CalculateDistanceMeters(float lat1, float lon1, float lat2, float lon2)
    {
        float lat1Rad = lat1 * Mathf.Deg2Rad;
        float lat2Rad = lat2 * Mathf.Deg2Rad;
        float dLat = (lat2 - lat1) * Mathf.Deg2Rad;
        float dLon = (lon2 - lon1) * Mathf.Deg2Rad;

        float a = Mathf.Sin(dLat * 0.5f) * Mathf.Sin(dLat * 0.5f) +
                  Mathf.Cos(lat1Rad) * Mathf.Cos(lat2Rad) *
                  Mathf.Sin(dLon * 0.5f) * Mathf.Sin(dLon * 0.5f);
        float c = 2.0f * Mathf.Atan2(Mathf.Sqrt(a), Mathf.Sqrt(1.0f - a));
        return 6371000.0f * c;
    }

    private float CalculateBearing(float lat1, float lon1, float lat2, float lon2)
    {
        float dLon = (lon2 - lon1) * Mathf.Deg2Rad;
        float y = Mathf.Sin(dLon) * Mathf.Cos(lat2 * Mathf.Deg2Rad);
        float x = Mathf.Cos(lat1 * Mathf.Deg2Rad) * Mathf.Sin(lat2 * Mathf.Deg2Rad) -
                  Mathf.Sin(lat1 * Mathf.Deg2Rad) * Mathf.Cos(lat2 * Mathf.Deg2Rad) * Mathf.Cos(dLon);
        float brng = Mathf.Atan2(y, x) * Mathf.Rad2Deg;
        return (brng + 360) % 360;
    }

    private void OnDestroy()
    {
        if (Input.location.status == LocationServiceStatus.Running)
        {
            Input.location.Stop();
        }
    }
}
