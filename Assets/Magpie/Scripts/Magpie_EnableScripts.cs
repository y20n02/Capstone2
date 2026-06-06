using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Magpie_EnableScripts : MonoBehaviour
{
    private bool enabled = true;
    // Start is called before the first frame update
    void Start()
    {

    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetMouseButtonDown(2))
        {
            enabled =! enabled;
        }
        if (enabled==true)
        {
            GetComponent<Magpie_Camera>().enabled = true;
        }
        if (enabled==false)
        {
            GetComponent<Magpie_Camera>().enabled = false;
        }
    }
}
