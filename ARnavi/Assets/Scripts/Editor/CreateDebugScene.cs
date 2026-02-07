using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

public class CreateDebugScene
{
    [MenuItem("Tools/Create Debug Scene")]
    public static void Create()
    {
        // New Scene
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        
        // Camera
        GameObject cameraObj = new GameObject("Main Camera");
        Camera camera = cameraObj.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0, 0.5f, 0, 1); // Dark Green for visibility
        camera.transform.position = new Vector3(0, 0, -10);
        camera.allowHDR = false;
        camera.allowMSAA = false;
        
        // Disable Post Processing for URP
        var cameraData = cameraObj.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        cameraData.renderPostProcessing = false;
        cameraData.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;

        cameraObj.tag = "MainCamera";
        
        // Light
        GameObject lightObj = new GameObject("Directional Light");
        Light light = lightObj.AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50, -30, 0);
        
        // Cube
        GameObject cubeObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cubeObj.transform.SetParent(cameraObj.transform); // Attach to camera
        cubeObj.transform.localPosition = new Vector3(0, 0, 5); // 5m in front of camera
        cubeObj.AddComponent<Rotator>(); // Simple rotator script we'll make
        
        // Save
        string path = "Assets/Scenes/DebugScene.unity";
        EditorSceneManager.SaveScene(scene, path);
        
        // Add to Build Settings
        var original = EditorBuildSettings.scenes;
        var newSettings = new EditorBuildSettingsScene[original.Length + 1];
        System.Array.Copy(original, newSettings, original.Length);
        newSettings[newSettings.Length - 1] = new EditorBuildSettingsScene(path, true);
        EditorBuildSettings.scenes = newSettings;
        
        Debug.Log("DebugScene Created and Added to Build Settings!");
    }
}

