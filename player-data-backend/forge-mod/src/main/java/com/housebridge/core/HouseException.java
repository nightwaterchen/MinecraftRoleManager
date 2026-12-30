package com.housebridge.core;

/** An error whose message is shown to the player as is (Chinese, without the prefix). */
public class HouseException extends RuntimeException {
    public HouseException(String message) {
        super(message);
    }

    public HouseException(String message, Throwable cause) {
        super(message, cause);
    }
}
