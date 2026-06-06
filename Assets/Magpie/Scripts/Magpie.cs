using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Magpie : MonoBehaviour
{
    private Animator magpie;
    public GameObject camera;

    void Start()
    {
        magpie = GetComponent<Animator>();
    }


    void Update()
    {
        if (magpie.GetCurrentAnimatorStateInfo(0).IsName("idle"))
        {
            magpie.SetBool("landing", false);
            magpie.SetBool("takeoff", false);
            magpie.SetBool("flyleft", false);
            magpie.SetBool("flyright", false);
            magpie.SetBool("fly", false);
            magpie.SetBool("eat", false);
            magpie.SetBool("backward", false);
        }
        if (magpie.GetCurrentAnimatorStateInfo(0).IsName("fly"))
        {
            magpie.SetBool("takeoff", false);
            magpie.SetBool("attack", false);
            magpie.SetBool("landing2", false);
        }
        if (Input.GetKeyDown(KeyCode.Space))
        {
            magpie.SetBool("idle", false);
            magpie.SetBool("takeoff", true);
            magpie.SetBool("landing", true);
            magpie.SetBool("fly", false);
            magpie.SetBool("flyleft", false);
            magpie.SetBool("flyright", false);
            magpie.SetBool("glide", false);
            magpie.SetBool("landing2", true);
        }
        if (Input.GetMouseButtonDown(1))
        {
            magpie.SetBool("glide", true);
            magpie.SetBool("fly", false);
            magpie.SetBool("flyleft", false);
            magpie.SetBool("flyright", false);
        }
        if (Input.GetKeyDown(KeyCode.W))
        {
            magpie.SetBool("fly", true);
            magpie.SetBool("glide", false);
        }
        if (Input.GetKeyDown(KeyCode.A))
        {
            magpie.SetBool("flyleft", true);
            magpie.SetBool("fly", false);
            magpie.SetBool("glide", false);
            magpie.SetBool("landing2", false);
        }
        if (Input.GetKeyDown(KeyCode.D))
        {
            magpie.SetBool("flyright", true);
            magpie.SetBool("fly", false);
            magpie.SetBool("glide", false);
            magpie.SetBool("landing2", false);
        }
        if (Input.GetKeyDown(KeyCode.S))
        {
            magpie.SetBool("backward", true);
            magpie.SetBool("idle", false);
        }
        if (Input.GetKeyUp(KeyCode.S))
        {
            magpie.SetBool("backward", false);
            magpie.SetBool("idle", true);
        }
        if (Input.GetKeyUp(KeyCode.A))
        {
            magpie.SetBool("flyleft", false);
            magpie.SetBool("fly", true);
        }
        if (Input.GetKeyUp(KeyCode.D))
        {
            magpie.SetBool("flyright", false);
            magpie.SetBool("fly", true);
        }
        if (Input.GetKeyDown(KeyCode.W))
        {
            magpie.SetBool("walk", true);
            magpie.SetBool("idle", false);
        }
        if (Input.GetKeyUp(KeyCode.W))
        {
            magpie.SetBool("walk", false);
            magpie.SetBool("idle", true);
        }
        if (Input.GetKeyDown(KeyCode.A))
        {
            magpie.SetBool("walkleft", true);
            magpie.SetBool("walk", false);
            magpie.SetBool("idle", false);
        }
        if (Input.GetKeyUp(KeyCode.A))
        {
            magpie.SetBool("walkleft", false);
            magpie.SetBool("idle", true);
        }
        if (Input.GetKeyDown(KeyCode.D))
        {
            magpie.SetBool("walkright", true);
            magpie.SetBool("walk", false);
            magpie.SetBool("idle", false);
        }
        if (Input.GetKeyUp(KeyCode.D))
        {
            magpie.SetBool("walkright", false);
            magpie.SetBool("idle", true);
        }
        if (Input.GetKeyDown(KeyCode.E))
        {
            magpie.SetBool("eat", true);
            magpie.SetBool("idle", false);
        }
        if (Input.GetMouseButtonDown(0))
        {
            magpie.SetBool("attack", true);
            magpie.SetBool("fly", false);
            magpie.SetBool("flyleft", false);
            magpie.SetBool("flyright", false);
        }

    }
}
