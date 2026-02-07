using UnityEngine;
using UnityEngine.XR.ARFoundation;
using System.Collections;

/// <summary>
/// ARNAV_CONSTITUTION.md Phase 1 に準拠したワールド整列マネージャー
/// </summary>
public class ARWorldAligner : MonoBehaviour
{
    [Header("Alignment Settings")]
    [SerializeField] private ARSessionOrigin _arSessionOrigin; // Legacy support (or XROrigin)
    [SerializeField] private Camera _arCamera;

    // ENU原点 (Origin Anchor) - ナビ開始時に一度だけ設定され、以降は固定される
    private double _originLat;
    private double _originLon;
    private bool _isOriginSet = false;

    // ワールド回転補正 (Heading Bias)
    // ENU North (z+) と Unity World Forward (z+) のズレ
    // Unity Yaw = ENU Yaw - _yawOffsetDeg
    private float _yawOffsetDeg = 0f;
    private bool _isAligned = false;

    public bool IsAligned => _isAligned;
    public double OriginLat => _originLat;
    public double OriginLon => _originLon;
    public float YawOffset => _yawOffsetDeg;

    private void Awake()
    {
        if (_arSessionOrigin == null) _arSessionOrigin = FindObjectOfType<ARSessionOrigin>();
        if (_arCamera == null) _arCamera = Camera.main;
    }

    /// <summary>
    /// 初期整列を実行し、ENU原点とYaw回転を固定する。
    /// Phase 1では一度しか呼ばない前提。
    /// </summary>
    /// <param name="originLat">現在地の緯度 (Origin)</param>
    /// <param name="originLon">現在地の経度 (Origin)</param>
    /// <param name="northHeadingDeg">真北の方位 (0=North, 90=East)</param>
    public void InitializeAlignment(double originLat, double originLon, float northHeadingDeg)
    {
        if (_isOriginSet)
        {
            Debug.LogWarning("Alignment already initialized. Ignoring Phase 1 reconfiguration.");
            return;
        }

        // 1. Origin Anchorの設定
        _originLat = originLat;
        _originLon = originLon;
        _isOriginSet = true;

        // 2. Yaw Offsetの決定
        // 目的: ENUのNorth(z+) と UnityのForward(z+) を一致させる
        // 現実の北が northHeadingDeg (例: 90度=東 を向いている) のとき、
        // スマホ/グラスのUnity Yawも (理論上) 90度 になっているはずである (Compass同期時)。
        // 
        // しかし、AR Worldの座標系(=起動時の向き) は 0度 = 起動方向 となっている。
        // つまり、Unity Yaw = (Real Yaw) - (AR World Yaw Bias)
        
        // ここでは単純化して考える:
        // 「ENU座標(North=Z)を Unityワールドに置くとき、どれだけ回転させるか」
        // northHeadingDeg は「デバイスが向いている真北の方位」
        float currentUnityYaw = _arCamera.transform.eulerAngles.y;

        // Heading Bias (Yaw Offset) = Real Heading - Unity Yaw
        // 例: 北を向いている(Real=0)。Unityでは右を向いている(Yaw=90)。
        // Bias = 0 - 90 = -90.
        // ENU(0,0,1)(北) を Unityに変換 -> Rot(0, -90, 0) * (0,0,1) = (1,0,0)(東=Unity Right) ???
        // Unity Yaw 90 = East... 整合しない。
        
        // 正しい定義:
        // Unity Yaw: Y軸周り、Z軸基準。
        // Real Heading: 真北基準(0)、時計回り。
        
        // 補正量(_yawOffsetDeg) は「Unity空間上のNorthの方角」とする。
        // CurrentUnityYaw が指す現実は RealHeading。
        // UnityNorthYaw = CurrentUnityYaw - RealHeading
        
        // 例: 北を向いている(Real=0)。Unity Yaw=45。
        // 北(Real=0) は Unity空間の 45度 の方向にあるはず。
        // _yawOffsetDeg = 45 - 0 = 45.
        
        // 例: 東を向いている(Real=90)。Unity Yaw=45。
        // 北(Real=0) は 東(90) から -90度。
        // Unity空間では 45 - 90 = -45度 (=315度) の方向にあるはず。
        
        _yawOffsetDeg = currentUnityYaw - northHeadingDeg;
        
        // 正規化 (0-360)
        if (_yawOffsetDeg < 0) _yawOffsetDeg += 360f;
        
        _isAligned = true;
        Debug.Log($"Initialized Alignment. Origin:({_originLat:F6}, {_originLon:F6}), NorthHeading:{northHeadingDeg}, UnityYaw:{currentUnityYaw} -> Offset:{_yawOffsetDeg}");
    }

    /// <summary>
    /// ENU座標 (x=East, z=North) を Unity World座標に変換する
    /// </summary>
    public Vector3 EnuToWorld(Vector3 enuCoords)
    {
        if (!_isAligned)
        {
            Debug.LogError("ARWorldAligner not initialized!");
            return Vector3.zero;
        }

        // ENU座標系: Z=North, X=East
        // これを Unity空間の「北の方角(_yawOffsetDeg)」に合わせて回転させる
        
        // 回転: Y軸周りに _yawOffsetDeg だけ回転
        Quaternion rotation = Quaternion.Euler(0, _yawOffsetDeg, 0);
        return rotation * enuCoords;
    }
}
