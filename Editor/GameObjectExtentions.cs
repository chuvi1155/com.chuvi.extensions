using UnityEngine;
using System.Collections;
using UnityEditor;
using System.Collections.Generic;
using System;

[InitializeOnLoad]
public class GameObjectExtentions : MonoBehaviour
{
    static Texture2D texture;
#if UNITY_6000_7
    static Dictionary<EntityId, GameObject> objects;
#else
    static Dictionary<int, GameObject> objects; 
#endif

    static GameObjectExtentions()
    {
        texture = Texture2D.whiteTexture;

        EditorApplication.update += UpdateCB;

#if UNITY_6000_7
        EditorApplication.hierarchyWindowItemByEntityIdOnGUI += HierarchyItemByEntityIdCB;
#else
        EditorApplication.hierarchyWindowItemOnGUI += HierarchyItemCB;
#endif
    }

    static void UpdateCB()
    {
        GameObject[] go1 = Resources.FindObjectsOfTypeAll<GameObject>();
#if UNITY_6000_7
        if (objects == null) objects = new Dictionary<EntityId, GameObject>();
        else objects.Clear();
#else
        if (objects == null) objects = new Dictionary<int, GameObject>();
        else objects.Clear();
#endif

        foreach (GameObject g in go1)
        {
#if UNITY_6000_7
            objects.Add(g.GetEntityId(), g); 
#else
            objects.Add(g.GetInstanceID(), g); 
#endif
        }
    }

#if UNITY_6000_7
    private static void HierarchyItemByEntityIdCB(EntityId entityId, Rect selectionRect)
    {
        if (objects == null) return;
        if (objects.ContainsKey(entityId) && objects[entityId] != null)
        {
            Rect r = new Rect(selectionRect);
            r.x = r.xMax - 22;
            r.width = 18;
            r.height = 18;
            bool res = GUI.Toggle(r, objects[entityId].activeSelf, "");
            if (GUI.changed)
            {
                if (res != objects[entityId].activeSelf)
                {
                    objects[entityId].SetActive(res);
                    EditorUtility.SetDirty(objects[entityId]);
                }
            }
        }
    }
#else
    static void HierarchyItemCB(int instanceID, Rect selectionRect)
    {
        if (objects == null ) return;
        if (objects.ContainsKey(instanceID) && objects[instanceID] != null)
        {
            Rect r = new Rect(selectionRect);
            r.x = r.xMax - 22;
            r.width = 18;
            r.height = 18;
            bool res = GUI.Toggle(r, objects[instanceID].activeSelf, "");
            if (GUI.changed)
            {
                if (res != objects[instanceID].activeSelf)
                {
                    objects[instanceID].SetActive(res);
                    EditorUtility.SetDirty(objects[instanceID]); 
                }
            }
        }
    }
#endif
}
