package com.dvoroviki.r1;

import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.nio.charset.StandardCharsets;
import java.security.KeyPairGenerator;
import java.security.KeyStore;
import java.security.PrivateKey;
import java.security.Signature;
import java.security.spec.ECGenParameterSpec;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** OS-keystore handles only, compiled in the existing activity Android library.
 * Never exports, logs or stores private key bytes. */
public final class SecureBridge {
    private static final String STORE = "AndroidKeyStore";
    private SecureBridge() {}
    private static KeyStore store() throws Exception {
        KeyStore result = KeyStore.getInstance(STORE); result.load(null); return result;
    }
    private static void alias(String value) {
        if (value == null || !value.matches("dvoroviki\\.r1\\.(p256|aes)\\.[0-9a-f]{64}"))
            throw new IllegalArgumentException("Invalid protected alias");
    }
    public static synchronized void ensureSigning(String name, boolean allowCreate) throws Exception {
        alias(name); KeyStore keys = store();
        if (keys.containsAlias(name)) {
            if (!(keys.getKey(name, null) instanceof PrivateKey) || keys.getCertificate(name) == null)
                throw new IllegalStateException("Invalid existing protected identity");
            return;
        }
        if (!allowCreate) throw new IllegalStateException("Missing existing identity; explicit recovery required");
        KeyPairGenerator generator = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, STORE);
        generator.initialize(new KeyGenParameterSpec.Builder(name, KeyProperties.PURPOSE_SIGN | KeyProperties.PURPOSE_VERIFY)
            .setAlgorithmParameterSpec(new ECGenParameterSpec("secp256r1"))
            .setDigests(KeyProperties.DIGEST_SHA256).setUserAuthenticationRequired(false).build());
        generator.generateKeyPair();
    }
    public static synchronized String publicSpki(String name) throws Exception {
        alias(name); KeyStore keys = store();
        if (!keys.containsAlias(name) || keys.getCertificate(name) == null) throw new IllegalStateException("Identity missing");
        return Base64.encodeToString(keys.getCertificate(name).getPublicKey().getEncoded(), Base64.NO_WRAP);
    }
    public static synchronized String signP1363(String name, String text) throws Exception {
        alias(name);
        if (text == null || text.length() == 0 || text.length() > 2048) throw new IllegalArgumentException("Challenge bound");
        Signature signing = Signature.getInstance("SHA256withECDSA");
        signing.initSign((PrivateKey)store().getKey(name, null));
        signing.update(text.getBytes(StandardCharsets.UTF_8));
        byte[] der = signing.sign(); byte[] raw = derToP1363(der);
        return Base64.encodeToString(raw, Base64.NO_WRAP);
    }
    public static byte[] derToP1363(byte[] der) {
        if (der == null || der.length < 8 || der.length > 72 || (der[0] & 255) != 48 || (der[1] & 255) != der.length - 2)
            throw new IllegalArgumentException("Invalid DER sequence");
        byte[] result = new byte[64]; int cursor = 2;
        for (int component = 0; component < 2; component++) {
            if (cursor + 2 > der.length || (der[cursor++] & 255) != 2) throw new IllegalArgumentException("Invalid DER integer");
            int length = der[cursor++] & 255;
            if (length < 1 || length > 33 || cursor + length > der.length || (der[cursor] & 128) != 0)
                throw new IllegalArgumentException("Invalid DER scalar");
            if (length > 1 && der[cursor] == 0) {
                if ((der[cursor + 1] & 128) == 0) throw new IllegalArgumentException("Noncanonical DER scalar");
                cursor++; length--;
            }
            if (length > 32) throw new IllegalArgumentException("P256 scalar bound");
            System.arraycopy(der, cursor, result, component * 32 + 32 - length, length); cursor += length;
        }
        if (cursor != der.length) throw new IllegalArgumentException("Trailing DER bytes");
        return result;
    }
    private static SecretKey encryptionKey(String name, boolean create) throws Exception {
        alias(name); KeyStore keys = store();
        if (!keys.containsAlias(name)) {
            if (!create) throw new IllegalStateException("Missing protected record key");
            KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, STORE);
            generator.init(new KeyGenParameterSpec.Builder(name, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setRandomizedEncryptionRequired(true).setUserAuthenticationRequired(false).build());
            generator.generateKey();
        }
        return (SecretKey)store().getKey(name, null);
    }
    private static void bound(String scope, byte[] bytes) {
        if (scope == null || scope.length() == 0 || scope.length() > 4096 || bytes == null || bytes.length == 0 || bytes.length > 3 * 1024 * 1024 + 32)
            throw new IllegalArgumentException("Protected record bound");
    }
    public static synchronized byte[] protect(String name, String scope, byte[] plain) throws Exception {
        bound(scope, plain); if (plain.length > 3 * 1024 * 1024) throw new IllegalArgumentException("Plaintext bound");
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE, encryptionKey(name, true)); cipher.updateAAD(scope.getBytes(StandardCharsets.UTF_8));
        byte[] iv = cipher.getIV(); if (iv.length != 12) throw new IllegalStateException("Unexpected GCM nonce");
        byte[] encrypted = cipher.doFinal(plain); byte[] record = new byte[4 + iv.length + encrypted.length];
        record[0] = 'D'; record[1] = 'V'; record[2] = 'K'; record[3] = 1;
        System.arraycopy(iv, 0, record, 4, iv.length); System.arraycopy(encrypted, 0, record, 16, encrypted.length);
        return record;
    }
    public static synchronized byte[] unprotect(String name, String scope, byte[] record) throws Exception {
        bound(scope, record);
        if (record.length < 33 || record[0] != 'D' || record[1] != 'V' || record[2] != 'K' || record[3] != 1)
            throw new IllegalArgumentException("Protected format/version mismatch");
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, encryptionKey(name, false), new GCMParameterSpec(128, Arrays.copyOfRange(record, 4, 16)));
        cipher.updateAAD(scope.getBytes(StandardCharsets.UTF_8)); return cipher.doFinal(record, 16, record.length - 16);
    }
}
