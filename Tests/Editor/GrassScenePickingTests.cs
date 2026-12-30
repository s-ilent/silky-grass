using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkyGrass.Editor.Tests
{
    public sealed class GrassScenePickingTests
    {
        [Test]
        public void CarrierPickingDoesNotDisableAuthoringOrGround()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var mesh = new Mesh();
            var grass = new Material(Shader.Find("Silky Grass/Opaque Surface Field"));
            var ground = new Material(Shader.Find("Standard"));
            try
            {
                var system = new GameObject("System");
                SceneManager.MoveGameObjectToScene(system, scene);
                system.AddComponent<SilkyGrassAuthoring>();
                MeshRenderer Add(string name, Material material)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(system.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = material;
                    return r;
                }
                var carrier = Add("Carrier", grass);
                var surface = Add("Ground", ground);
                var visibility = SceneVisibilityManager.instance;
                GrassScenePicking.RegisterOutput(system);
                Assert.IsTrue(visibility.IsPickingDisabled(carrier.gameObject, false));
                Assert.IsFalse(visibility.IsPickingDisabled(system, false));
                Assert.IsFalse(visibility.IsPickingDisabled(surface.gameObject, false));
                Assert.IsTrue(carrier.enabled && carrier.gameObject.activeInHierarchy);
                Assert.AreSame(grass, carrier.sharedMaterial);
                Assert.AreSame(mesh, carrier.GetComponent<MeshFilter>().sharedMesh);
                GrassScenePicking.SetOutputVisibility(carrier.gameObject,true);
                Assert.IsTrue(visibility.IsHidden(carrier.gameObject));
                Assert.IsFalse(visibility.IsHidden(system));
                Assert.IsFalse(visibility.IsHidden(surface.gameObject));
                Assert.IsTrue(carrier.enabled && carrier.gameObject.activeInHierarchy);
                GrassScenePicking.SetOutputVisibility(carrier.gameObject,false);
                Assert.IsFalse(visibility.IsHidden(carrier.gameObject));
                Assert.IsTrue(visibility.IsPickingDisabled(carrier.gameObject,false));
                // An intentional picking override is not reset by another scan.
                visibility.EnablePicking(carrier.gameObject, false);
                GrassScenePicking.Refresh();
                Assert.IsFalse(visibility.IsPickingDisabled(carrier.gameObject, false));
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(grass);
                Object.DestroyImmediate(ground);
            }
        }
    }
}
