import argparse
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time

import uno


def make_property(name, value):
    prop = uno.createUnoStruct("com.sun.star.beans.PropertyValue")
    prop.Name = name
    prop.Value = value
    return prop


def connect_to_libreoffice(executable, profile):
    with socket.socket() as port_socket:
        port_socket.bind(("127.0.0.1", 0))
        port = port_socket.getsockname()[1]

    address = "socket,host=127.0.0.1,port={0};urp;StarOffice.ServiceManager".format(port)
    connection = "uno:" + address.replace("StarOffice.ServiceManager", "StarOffice.ComponentContext")
    profile_url = uno.systemPathToFileUrl(profile)
    log_path = os.path.join(profile, "soffice-startup.log")
    with open(log_path, "w", encoding="utf-8") as log:
        log.write("Executable: {0}\nAccept: {1}\nProfile: {2}\n".format(
            executable, address, profile_url
        ))
        log.flush()
        process = subprocess.Popen(
            [
                executable,
                "--headless",
                "--nologo",
                "--nodefault",
                "--nofirststartwizard",
                "--norestore",
                "-env:UserInstallation=" + profile_url,
                "--accept=" + address,
            ],
            stdin=subprocess.DEVNULL,
            stdout=log,
            stderr=log,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )

    resolver = uno.getComponentContext().ServiceManager.createInstanceWithContext(
        "com.sun.star.bridge.UnoUrlResolver",
        uno.getComponentContext(),
    )
    deadline = time.monotonic() + 60
    last_error = None
    while time.monotonic() < deadline:
        if process.poll() is not None:
            with open(log_path, "r", encoding="utf-8", errors="replace") as log:
                details = log.read().strip()
            raise RuntimeError(
                "LibreOffice s'est ferme avant d'accepter la connexion UNO. "
                + details
            )
        try:
            return process, resolver.resolve(connection)
        except Exception as error:
            last_error = error
            time.sleep(0.25)

    process.terminate()
    try:
        process.wait(timeout=10)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait()
    with open(log_path, "r", encoding="utf-8", errors="replace") as log:
        details = log.read().strip()
    raise RuntimeError(
        "Impossible de se connecter au service UNO de LibreOffice: {0}. {1}".format(
            last_error, details
        )
    )


def replace_placeholders(executable, document_path, replacements, check_only=False):
    if not os.path.isfile(document_path):
        raise FileNotFoundError("Document ODT introuvable: " + document_path)

    profile = tempfile.mkdtemp(prefix="GestionCandidatures-UNO-")
    process = None
    desktop = None
    document = None
    try:
        process, context = connect_to_libreoffice(executable, profile)
        desktop = context.ServiceManager.createInstanceWithContext(
            "com.sun.star.frame.Desktop",
            context,
        )
        document_url = uno.systemPathToFileUrl(os.path.abspath(document_path))
        document = desktop.loadComponentFromURL(
            document_url,
            "_blank",
            0,
            (
                make_property("Hidden", True),
                make_property("ReadOnly", check_only),
                make_property("UpdateDocMode", 3),
            ),
        )
        if document is None:
            raise RuntimeError("LibreOffice n'a pas pu ouvrir le document ODT.")

        fields = document.getTextFields().createEnumeration()
        matching_fields = []
        while fields.hasMoreElements():
            field = fields.nextElement()
            if not field.supportsService("com.sun.star.text.TextField.JumpEdit"):
                continue
            placeholder = field.getPropertyValue("PlaceHolder").strip()
            if placeholder in replacements:
                matching_fields.append((placeholder, field.getAnchor()))

        found = set()
        for placeholder, anchor in matching_fields:
            if not check_only:
                anchor.setString(replacements[placeholder])
            found.add(placeholder)

        missing = sorted(set(replacements) - found)
        if not check_only:
            document.store()
        return len(missing)
    finally:
        try:
            if document is not None:
                document.close(True)
        finally:
            try:
                if desktop is not None:
                    desktop.terminate()
            finally:
                if process is not None and process.poll() is None:
                    try:
                        process.wait(timeout=20)
                    except subprocess.TimeoutExpired:
                        process.terminate()
                        try:
                            process.wait(timeout=10)
                        except subprocess.TimeoutExpired:
                            process.kill()
                            process.wait()

                for attempt in range(40):
                    try:
                        shutil.rmtree(profile)
                        break
                    except FileNotFoundError:
                        break
                    except PermissionError:
                        if attempt == 39:
                            raise
                        time.sleep(0.25)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--executable", required=True)
    parser.add_argument("--document", required=True)
    parser.add_argument("--company")
    parser.add_argument("--location")
    parser.add_argument("--title")
    parser.add_argument("--last-name")
    parser.add_argument("--first-name")
    parser.add_argument("--result-file")
    parser.add_argument("--check-only", action="store_true")
    arguments = parser.parse_args()

    replacements = {}
    if arguments.company is not None:
        replacements["Nom de l'entreprise"] = arguments.company
    if arguments.location is not None:
        replacements["Lieu de l'entreprise"] = arguments.location
    if arguments.title is not None:
        replacements["Intitulé de l'offre"] = arguments.title
    if arguments.last_name is not None:
        replacements["Nom"] = arguments.last_name
    if arguments.first_name is not None:
        replacements["Prénom"] = arguments.first_name
    if not replacements:
        parser.error("Indiquez au moins un champ à pré-instancier.")

    missing_count = replace_placeholders(
        arguments.executable,
        arguments.document,
        replacements,
        arguments.check_only,
    )
    if arguments.result_file:
        with open(arguments.result_file, "w", encoding="ascii") as result_file:
            result_file.write(str(missing_count))
    print(missing_count)


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
