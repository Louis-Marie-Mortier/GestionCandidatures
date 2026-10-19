import base64
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import traceback
import uuid

import uno


HEADERS = (
    "dossier",
    "date_telechargement",
    "url",
    "site_emploi",
    "entreprise",
    "intitule_poste",
)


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
                "LibreOffice s'est ferme avant d'accepter la connexion UNO. " + details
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


def record_to_row(record):
    return (
        record.get("folderName") or "",
        record.get("dateDownloaded") or "",
        record.get("url") or "",
        record.get("siteEmploi") or "",
        record.get("entreprise") or "",
        record.get("intitulePoste") or "",
    )


def value_as_text(value):
    if value is None:
        return ""
    if isinstance(value, float) and value.is_integer():
        return str(int(value))
    return str(value)


def read_sheet_records(sheet):
    cursor = sheet.createCursor()
    cursor.gotoEndOfUsedArea(True)
    last_row = cursor.getRangeAddress().EndRow
    data = sheet.getCellRangeByName("A1:F{0}".format(last_row + 1)).getDataArray()
    header = tuple(value_as_text(value) for value in data[0])
    if header != HEADERS:
        raise ValueError("L'en-tete du classeur candidatures.ods est invalide.")

    records = []
    for row_number, row in enumerate(data[1:], 2):
        values = tuple(value_as_text(value) for value in row)
        if not any(value != "" for value in values):
            continue
        if len(values) != len(HEADERS) or not values[0] or not values[1] or not values[2]:
            raise ValueError(
                "La ligne {0} du classeur candidatures.ods est invalide.".format(row_number)
            )
        records.append({
            "folderName": values[0],
            "dateDownloaded": values[1],
            "url": values[2],
            "siteEmploi": values[3],
            "entreprise": values[4],
            "intitulePoste": values[5],
        })
    return records


def write_records_to_sheet(sheet, records):
    rows = [HEADERS]
    rows.extend(record_to_row(record) for record in records)
    cursor = sheet.createCursor()
    cursor.gotoEndOfUsedArea(True)
    last_used_row = cursor.getRangeAddress().EndRow + 1
    last_row = max(last_used_row, len(rows))
    sheet.getCellRangeByName("A1:F{0}".format(last_row)).clearContents(31)
    sheet.getCellRangeByName("A1:F{0}".format(len(rows))).setDataArray(tuple(rows))


def remove_record_row(sheet, folder_name):
    cursor = sheet.createCursor()
    cursor.gotoEndOfUsedArea(True)
    last_row = cursor.getRangeAddress().EndRow
    rows = sheet.getCellRangeByName("A2:A{0}".format(last_row + 1)).getDataArray()
    matching_rows = [
        row_index + 1
        for row_index, row in enumerate(rows)
        if value_as_text(row[0]) == folder_name
    ]
    if len(matching_rows) != 1:
        raise ValueError(
            "Le dossier ne correspond pas a une ligne unique du classeur candidatures.ods."
        )
    sheet.getRows().removeByIndex(matching_rows[0], 1)


def save_ods(document, ods_path):
    temporary_path = os.path.join(
        os.path.dirname(ods_path),
        ".candidatures-{0}.ods".format(uuid.uuid4().hex),
    )
    try:
        document.storeAsURL(
            uno.systemPathToFileUrl(temporary_path),
            (
                make_property("FilterName", "calc8"),
                make_property("Overwrite", True),
            ),
        )
        document.close(True)
        os.replace(temporary_path, ods_path)
    finally:
        if os.path.exists(temporary_path):
            os.remove(temporary_path)


def create_registry(desktop, ods_path):
    records = []
    document = desktop.loadComponentFromURL(
        "private:factory/scalc",
        "_blank",
        0,
        (make_property("Hidden", True),),
    )
    if document is None:
        raise RuntimeError("LibreOffice n'a pas pu creer le classeur du registre.")
    try:
        sheet = document.getSheets().getByIndex(0)
        sheet.setName("Candidatures")
        write_records_to_sheet(sheet, records)
        save_ods(document, ods_path)
        document = None
    finally:
        if document is not None:
            document.close(True)


def open_registry(desktop, ods_path):
    if not os.path.isfile(ods_path):
        create_registry(desktop, ods_path)
    document = desktop.loadComponentFromURL(
        uno.systemPathToFileUrl(os.path.abspath(ods_path)),
        "_blank",
        0,
        (
            make_property("Hidden", True),
            make_property("ReadOnly", False),
            make_property("UpdateDocMode", 3),
        ),
    )
    if document is None:
        raise RuntimeError("LibreOffice n'a pas pu ouvrir le classeur candidatures.ods.")
    return document


def execute(executable, operation, ods_path, payload):
    os.makedirs(os.path.dirname(os.path.abspath(ods_path)), exist_ok=True)
    profile = tempfile.mkdtemp(prefix="GestionCandidatures-ODS-")
    process = None
    desktop = None
    document = None
    try:
        process, context = connect_to_libreoffice(executable, profile)
        desktop = context.ServiceManager.createInstanceWithContext(
            "com.sun.star.frame.Desktop",
            context,
        )
        document = open_registry(desktop, ods_path)
        sheet = document.getSheets().getByIndex(0)
        records = read_sheet_records(sheet)

        if operation == "list":
            return records
        if operation == "remove":
            if not isinstance(payload, str):
                raise ValueError("Le nom du dossier a supprimer est invalide.")
            matches = [record for record in records if record["folderName"] == payload]
            if len(matches) != 1:
                raise ValueError(
                    "Le dossier ne correspond pas a une ligne unique du classeur candidatures.ods."
                )
            remove_record_row(sheet, payload)
            save_ods(document, ods_path)
            document = None
            return [record for record in records if record["folderName"] != payload]
        if operation == "append":
            if not isinstance(payload, dict):
                raise ValueError("La candidature a ajouter est invalide.")
            record = {
                "folderName": payload.get("folderName") or "",
                "dateDownloaded": payload.get("dateDownloaded") or "",
                "url": payload.get("url") or "",
                "siteEmploi": payload.get("siteEmploi") or "",
                "entreprise": payload.get("entreprise") or "",
                "intitulePoste": payload.get("intitulePoste") or "",
            }
            if not record["folderName"] or not record["dateDownloaded"] or not record["url"]:
                raise ValueError("La candidature a ajouter ne contient pas les champs obligatoires.")
            records.append(record)
        else:
            raise ValueError("Operation de registre UNO inconnue: " + operation)

        write_records_to_sheet(sheet, records)
        save_ods(document, ods_path)
        document = None
        return records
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
                remove_profile(profile)


def remove_profile(profile):
    for attempt in range(40):
        try:
            shutil.rmtree(profile)
            return
        except FileNotFoundError:
            return
        except PermissionError:
            if attempt == 39:
                raise
            time.sleep(0.25)


def main():
    if len(sys.argv) != 5:
        raise ValueError(
            "Usage: manage-applications-ods.py soffice.exe operation register.ods payload"
        )
    executable, operation, ods_path, payload_base64 = sys.argv[1:]
    payload_json = (
        base64.b64decode(payload_base64).decode("utf-8")
        if payload_base64
        else ""
    )
    payload = json.loads(payload_json) if payload_json else None
    result = execute(executable, operation, ods_path, payload)
    print(json.dumps(result, ensure_ascii=True))


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(str(error), file=sys.stderr)
        traceback.print_exc(file=sys.stderr)
        sys.exit(1)
