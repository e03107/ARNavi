using NUnit.Framework;
using UnityEngine;

public class GeoUtilsTests
{
    // 東京駅 (基準)
    private const double TokyoLat = 35.681236;
    private const double TokyoLon = 139.767125;

    // 有楽町駅 (南へ約500-600m)
    private const double YurakuchoLat = 35.675069;
    private const double YurakuchoLon = 139.763328;

    // 秋葉原駅 (北へ約1.8km)
    private const double AkibaLat = 35.698383;
    private const double AkibaLon = 139.773072;

    [Test]
    public void EnuAxes_ShouldBe_EastIsX_NorthIsZ()
    {
        // 1. 東方向のテスト
        // 経度のみプラス (0.0001度 = 約9-11m)
        Vector3 eastEnu = GeoUtils.GeoToEnu(TokyoLat, TokyoLon + 0.0001, TokyoLat, TokyoLon);
        Debug.Log($"East Test (0.0001 deg lon): {eastEnu}");
        
        Assert.IsTrue(eastEnu.x > 0, "East movement should result in positive X");
        Assert.IsTrue(Mathf.Abs(eastEnu.z) < 1.0f, "Pure East movement should have minimal Z change");

        // 2. 北方向のテスト
        // 緯度のみプラス (0.0001度 = 約11m)
        Vector3 northEnu = GeoUtils.GeoToEnu(TokyoLat + 0.0001, TokyoLon, TokyoLat, TokyoLon);
        Debug.Log($"North Test (0.0001 deg lat): {northEnu}");

        Assert.IsTrue(northEnu.z > 0, "North movement should result in positive Z");
        Assert.IsTrue(Mathf.Abs(northEnu.x) < 1.0f, "Pure North movement should have minimal X change");
    }

    [Test]
    public void GeoToEnu_Distance_Accuracy_Check()
    {
        // 東京駅 -> 有楽町駅
        // 国土地理院計算サイト等での測地線長: 約757.6m
        
        Vector3 enu = GeoUtils.GeoToEnu(YurakuchoLat, YurakuchoLon, TokyoLat, TokyoLon);
        float distance = enu.magnitude;

        Debug.Log($"Tokyo -> Yurakucho: {distance}m");

        // 誤差範囲の許容 (Phase 1基準: 750mに対して数m〜10m程度の誤差はヒュベニ近似として許容できるが、
        // ユーザー指示の「10mで0.5m以内(5%)」という基準に照らすと、
        // 750mなら37.5m以内の誤差ならOK。実測と比較して極端に外れていなければ良い。)
        
        // 757.6m に対して +/- 5% (720m - 795m)
        Assert.IsTrue(distance > 720f && distance < 795f, "Distance should be reasonably close to 757m");
    }

    [Test]
    public void EnuToGeo_Reversibility_Check()
    {
        // 10m移動の可逆性テスト
        Vector3 originalEnu = new Vector3(10f, 0f, 10f); // 北東へ約14m
        (double lat, double lon) = GeoUtils.EnuToGeo(originalEnu, TokyoLat, TokyoLon);
        
        Vector3 revertedEnu = GeoUtils.GeoToEnu(lat, lon, TokyoLat, TokyoLon);
        float error = Vector3.Distance(originalEnu, revertedEnu);

        Debug.Log($"Reversibility Error: {error}m");
        
        // ユーザー要件: 10m移動に対して誤差 <= 0.5m
        Assert.Less(error, 0.5f, "Re-conversion error should be less than 0.5m for small movements");
    }
}
