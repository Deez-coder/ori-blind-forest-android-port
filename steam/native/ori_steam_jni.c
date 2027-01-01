/* Ori BF Port Steam sync: the JNI glue.
 *
 * Two Java classes call in here, both in the launcher process (the game in ":game" never talks to Steam):
 *   com.oriport.android.steam.SteamAccount  the sign-in: a QR code the Steam app approves, and the device's
 *                                            own key that comes back (never a password, never typed here)
 *   com.oriport.android.steam.SteamCloud    the saves: one session at a time, list / get / put / remove / close
 *
 * Based on TboiDroid Duo's steam_jni.c (Copyright (C) 2026 espi0207, <https://github.com/espi0207/tboidroid-duo>,
 * GPL-3.0-only): the auth and cloud halves are the same code with the class names changed; the achievements
 * half (steam_link.c, steam_game.c, steam_stats.c) is not ported — this port syncs saves only.
 * The calls that talk to Steam block: Java must never make them on the screen's thread.
 *
 * GPL-3.0-or-later, part of Ori BF Port. */
#include <jni.h>
#include <pthread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "steam_cloud.h"
#include "cm/native_steamauth.h"
#include "cm/native_steamcm.h"
#include "cm/native_qr.h"
#include "android_steam_tls.h"

extern void sec_wipe(void *p, size_t n);
extern void ori_log(const char *f, ...);

#define ACCOUNT_JNI(name) Java_com_oriport_android_steam_SteamAccount_##name
#define CLOUD_JNI(name)   Java_com_oriport_android_steam_SteamCloud_##name

/* One at a time talks to Steam: the client has one set of buffers (the CM transport holds the session open
 * between its open and close, so the auth calls and the cloud calls share this one mutex). */
pthread_mutex_t steam_one = PTHREAD_MUTEX_INITIALIZER;
static isaac_steamauth_session g_auth;
static int g_open;

/* ------------------------------------------------------------ the account (SteamAccount.java) */

/** What the QR code says, or null. */
JNIEXPORT jstring JNICALL ACCOUNT_JNI(begin)(JNIEnv *env, jclass cls, jstring device) {
    (void)cls;
    char e[200] = "";
    const char *d = (*env)->GetStringUTFChars(env, device, NULL);
    jstring r = NULL;
    if (!d) return NULL;
    pthread_mutex_lock(&steam_one);
    isaac_steamcm_device(d);
    g_open = !isaac_steamcm_web_open(e, sizeof e) && !isaac_steamauth_begin(isaac_steamcm_webapi, NULL, d, &g_auth, e, sizeof e);
    if (g_open) r = (*env)->NewStringUTF(env, g_auth.url);
    else isaac_steamcm_web_close();
    pthread_mutex_unlock(&steam_one);
    (*env)->ReleaseStringUTFChars(env, device, d);
    return r;
}

/** {"wait"}, {"code", url}, {"over"}, {"none"} (no connection), {"in", account number, its name, token} */
JNIEXPORT jobjectArray JNICALL ACCOUNT_JNI(poll)(JNIEnv *env, jclass cls) {
    (void)cls;
    static isaac_steamauth_result res;
    char e[200] = "", id[24];
    const char *t[4] = {"over"};
    int n = 1;
    pthread_mutex_lock(&steam_one);
    memset(&res, 0, sizeof res);
    if (g_open) switch (isaac_steamauth_poll(isaac_steamcm_webapi, NULL, &g_auth, &res, e, sizeof e)) {
        case ISAAC_STEAMAUTH_PENDING:    t[0] = "wait"; break;
        case ISAAC_STEAMAUTH_NEW_CODE:   t[0] = "code"; t[1] = g_auth.url; n = 2; break;
        case ISAAC_STEAMAUTH_APPROVED:
            snprintf(id, sizeof id, "%llu", (unsigned long long)res.steamid);
            t[0] = "in"; t[1] = id; t[2] = res.account; t[3] = res.token; n = 4;
            g_open = 0;
            break;
        case ISAAC_STEAMAUTH_EXPIRED:    g_open = 0; break;
        default:                         t[0] = "none";
    }
    if (!g_open) isaac_steamcm_web_close();
    jclass sc = (*env)->FindClass(env, "java/lang/String");
    jobjectArray a = (*env)->NewObjectArray(env, n, sc, NULL);
    for (int i = 0; a && i < n; ++i) {
        jstring s = (*env)->NewStringUTF(env, t[i]);
        (*env)->SetObjectArrayElement(env, a, i, s);
        (*env)->DeleteLocalRef(env, s);
    }
    sec_wipe(&res, sizeof res);
    pthread_mutex_unlock(&steam_one);
    return a;
}

/** Throws the session away and ends it with Steam, if it was still open. */
JNIEXPORT void JNICALL ACCOUNT_JNI(forget)(JNIEnv *env, jclass cls) {
    (void)env; (void)cls;
    pthread_mutex_lock(&steam_one);
    if (g_open) isaac_steamcm_web_close();
    g_open = 0;
    sec_wipe(&g_auth, sizeof g_auth);
    pthread_mutex_unlock(&steam_one);
}

/** The code's squares, row by row, 1 dark. Its side is the square root. */
JNIEXPORT jbyteArray JNICALL ACCOUNT_JNI(squares)(JNIEnv *env, jclass cls, jstring url) {
    (void)cls;
    const char *u = (*env)->GetStringUTFChars(env, url, NULL);
    if (!u) return NULL;
    static __thread uint8_t m[ISAAC_QR_MAX_SIZE * ISAAC_QR_MAX_SIZE];
    int n = isaac_qr_encode(u, strlen(u), -1, m);
    (*env)->ReleaseStringUTFChars(env, url, u);
    if (n <= 0) return NULL;
    jbyteArray a = (*env)->NewByteArray(env, n * n);
    if (a) (*env)->SetByteArrayRegion(env, a, 0, n * n, (const jbyte *)m);
    return a;
}

/** 0: Steam has forgotten this device, or had already; -1: it could not be told. */
JNIEXPORT jint JNICALL ACCOUNT_JNI(revoke)(JNIEnv *env, jclass cls, jstring account, jstring token) {
    (void)cls;
    char e[200] = "";
    const char *a = (*env)->GetStringUTFChars(env, account, NULL), *t = (*env)->GetStringUTFChars(env, token, NULL);
    int r = -1;
    if (a && t) {
        pthread_mutex_lock(&steam_one);
        r = isaac_steamcm_revoke(strtoull(a), t, 12000, e, sizeof e);
        pthread_mutex_unlock(&steam_one);
        if (r) ori_log("[steam] revoke: %s", e);
    }
    if (a) (*env)->ReleaseStringUTFChars(env, account, a);
    if (t) (*env)->ReleaseStringUTFChars(env, token, t);
    return r;
}

/** 1: the account has the game; 0: it does not; -1: no answer. (From TboiDroid Duo's steam_link_owns.) */
JNIEXPORT jint JNICALL ACCOUNT_JNI(owns)(JNIEnv *env, jclass cls, jint app, jstring account, jstring token) {
    (void)cls;
    char e[200] = "";
    const char *a = (*env)->GetStringUTFChars(env, account, NULL), *t = (*env)->GetStringUTFChars(env, token, NULL);
    int r = -1;
    if (a && t) {
        pthread_mutex_lock(&steam_one);
        isaac_steam_transport tr;
        if (isaac_steamcm_open(strtoull(a), t, 12000, &tr, e, sizeof e)) {
            ori_log("[steam] owns: %s", e);
        } else {
            r = tr.owns(tr.state, (uint32_t)app, e, sizeof e);
            if (r < 0) ori_log("[steam] owns: %s", e);
            tr.close(tr.state);
        }
        pthread_mutex_unlock(&steam_one);
    }
    if (a) (*env)->ReleaseStringUTFChars(env, account, a);
    if (t) (*env)->ReleaseStringUTFChars(env, token, t);
    return r;
}

/* ------------------------------------------------------------ the cloud (SteamCloud.java) */

/** 0, STEAM_CLOUD_NO_NET, STEAM_CLOUD_SIGN_IN_AGAIN or STEAM_CLOUD_NOT_OWNED. Keeps the session until close. */
JNIEXPORT jint JNICALL CLOUD_JNI(open)(JNIEnv *env, jclass cls, jint app, jstring account, jstring token, jstring device) {
    (void)cls;
    const char *a = (*env)->GetStringUTFChars(env, account, NULL), *t = (*env)->GetStringUTFChars(env, token, NULL),
                *d = (*env)->GetStringUTFChars(env, device, NULL);
    int r = -1;
    if (a && t) {
        isaac_steamcm_device(d ? d : "Ori BF Port");
        r = steam_cloud_open((uint32_t)app, strtoull(a), t);
    }
    if (a) (*env)->ReleaseStringUTFChars(env, account, a);
    if (t) (*env)->ReleaseStringUTFChars(env, token, t);
    if (d) (*env)->ReleaseStringUTFChars(env, device, d);
    return r;
}

/** {"name,sha,timestamp"} for every file, or null. */
JNIEXPORT jobjectArray JNICALL CLOUD_JNI(files)(JNIEnv *env, jclass cls) {
    (void)cls;
    const isaac_cloud_file *f;
    int n = steam_cloud_list(&f);
    if (n < 0) return NULL;
    jclass sc = (*env)->FindClass(env, "java/lang/String");
    jobjectArray a = (*env)->NewObjectArray(env, n, sc, NULL);
    for (int i = 0; a && i < n; ++i) {
        char s[160];
        snprintf(s, sizeof s, "%s,%s,%llu", f[i].name, f[i].sha_hex, (unsigned long long)f[i].timestamp);
        jstring j = (*env)->NewStringUTF(env, s);
        (*env)->SetObjectArrayElement(env, a, i, j);
        (*env)->DeleteLocalRef(env, j);
    }
    return a;
}

/** The file's bytes, or null. Good until the next call, so copy it before. */
JNIEXPORT jbyteArray JNICALL CLOUD_JNI(download)(JNIEnv *env, jclass cls, jstring name) {
    const char *n = (*env)->GetStringUTFChars(env, name, NULL);
    jbyteArray r = NULL;
    if (n) {
        const uint8_t *b; size_t len;
        if (!steam_cloud_get(n, &b, &len) && len) {
            r = (*env)->NewByteArray(env, (jsize)len);
            if (r) (*env)->SetByteArrayRegion(env, r, 0, (jsize)len, (const jbyte *)b);
        }
        (*env)->ReleaseStringUTFChars(env, name, n);
    }
    return r;
}

/** 0 when Steam has it (a duplicate counts), -1 when it could not. */
JNIEXPORT jint JNICALL CLOUD_JNI(upload)(JNIEnv *env, jclass cls, jstring name, jbyteArray bytes) {
    const char *n = (*env)->GetStringUTFChars(env, name, NULL);
    jsize len = bytes ? (*env)->GetArrayLength(env, bytes) : 0;
    int r = -1;
    if (n && len > 0) {
        uint8_t *b = (*env)->GetByteArrayElements(env, bytes, NULL);
        if (b) {
            r = steam_cloud_put(n, b, (size_t)len);
            (*env)->ReleaseByteArrayElements(env, bytes, b, JNI_ABORT);
        }
        (*env)->ReleaseStringUTFChars(env, name, n);
    }
    return r;
}

/** 0 or -1. */
JNIEXPORT jint JNICALL CLOUD_JNI(remove)(JNIEnv *env, jclass cls, jstring name) {
    const char *n = (*env)->GetStringUTFChars(env, name, NULL);
    int r = -1;
    if (n) { r = steam_cloud_delete(n); (*env)->ReleaseStringUTFChars(env, name, n); }
    return r;
}

/** Ends the session. */
JNIEXPORT void JNICALL CLOUD_JNI(close)(JNIEnv *env, jclass cls) {
    (void)env; (void)cls;
    steam_cloud_close();
}

/* ------------------------------------------------------------ */

JNIEXPORT jint JNI_OnLoad(JavaVM *vm, void *reserved) {
    (void)reserved;
    /* The TLS bridge finds SteamTls.java from the thread that loads the library; from one of the CM's own
     * threads Android would not find the app's classes. */
    android_steam_jni_init((void *)vm);
    return JNI_VERSION_1_6;
}