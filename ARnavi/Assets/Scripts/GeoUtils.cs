using UnityEngine;
using System;

/// <summary>
/// WGS84（緯度経度）とENU（East-North-Up）メートル座標の相互変換ユーティリティ
/// ARNAV_CONSTITUTION.md Phase 1 に準拠。
/// 純粋関数として実装し、高度(Up)は0固定とする。
/// </summary>
public static class GeoUtils
{
    // 地球の赤道半径 (メートル) - WGS84
    private const double EarthRadius = 6378137.0;

    /// <summary>
    /// 緯度経度 (WGS84) を ENU (メートル) 座標に変換する
    /// </summary>
    /// <param name="targetLat">対象の緯度</param>
    /// <param name="targetLon">対象の経度</param>
    /// <param name="refLat">基準点の緯度 (Origin Anchor)</param>
    /// <param name="refLon">基準点の経度 (Origin Anchor)</param>
    /// <returns>基準点からの相対位置。Unity座標系に基づき (x=East, y=0, z=North) を返す。</returns>
    public static Vector3 GeoToEnu(double targetLat, double targetLon, double refLat, double refLon)
    {
        // ヒュベニの公式を用いた短距離近似
        // 緯度1度あたりの距離、経度1度あたりの距離を計算
        
        double latRad = refLat * Math.PI / 180.0;
        
        // 子午線曲率半径 M (North-South) の近似: 1度あたり約111km
        // 卯酉線曲率半径 N (East-West) の近似
        // 簡易的にヒュベニの係数を使用
        double metersPerLat = 111132.954 - 559.822 * Math.Cos(2 * latRad) + 1.175 * Math.Cos(4 * latRad);
        double metersPerLon = 111132.954 * Math.Cos(latRad);

        double deltaLat = targetLat - refLat;
        double deltaLon = targetLon - refLon;

        float x = (float)(deltaLon * metersPerLon); // East
        float z = (float)(deltaLat * metersPerLat); // North

        // Phase 1 制約: 高度は扱わない (y=0)
        return new Vector3(x, 0, z);
    }

    /// <summary>
    /// ENU (メートル) 座標を 緯度経度 (WGS84) に変換する
    /// </summary>
    /// <param name="enu">ENU座標 (x=East, z=North)</param>
    /// <param name="refLat">基準点の緯度</param>
    /// <param name="refLon">基準点の経度</param>
    /// <returns>(Latitude, Longitude)</returns>
    public static (double, double) EnuToGeo(Vector3 enu, double refLat, double refLon)
    {
        double latRad = refLat * Math.PI / 180.0;
        double metersPerLat = 111132.954 - 559.822 * Math.Cos(2 * latRad) + 1.175 * Math.Cos(4 * latRad);
        double metersPerLon = 111132.954 * Math.Cos(latRad);

        double deltaLat = enu.z / metersPerLat;
        double deltaLon = enu.x / metersPerLon;

        return (refLat + deltaLat, refLon + deltaLon);
    }
}
