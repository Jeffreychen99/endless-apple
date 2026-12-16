"""Choose loopback listener ports without interfering with existing services."""
import errno
import socket


def available_spectator_port(preferred=0):
    """Port0 asks the OS; a busy explicit preference falls back to an OS choice.

    The native host binds after selection. A race is handled by its classified
    pre-login port failure and the supervisor's fresh-port retry.
    """
    with socket.socket(socket.AF_INET,socket.SOCK_STREAM) as probe:
        try:
            probe.bind(('127.0.0.1',preferred))
        except OSError as error:
            if error.errno!=errno.EADDRINUSE:raise
            probe.bind(('127.0.0.1',0))
        return probe.getsockname()[1]
