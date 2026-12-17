import json
import os
import smtplib
import ssl
import sys
from email.message import EmailMessage


def main():
    payload = json.load(sys.stdin)
    host = os.environ["OTP_SMTP_HOST"]
    port = int(os.environ["OTP_SMTP_PORT"])
    username = os.environ.get("OTP_SMTP_USERNAME", "")
    password = os.environ.get("OTP_SMTP_PASSWORD", "")
    use_tls = os.environ.get("OTP_SMTP_ENABLE_SSL", "true").lower() == "true"

    message = EmailMessage()
    message["From"] = payload["from"]
    message["To"] = payload["destination"]
    message["Subject"] = payload["subject"]
    message.set_content(payload["body"])

    context = ssl.create_default_context()
    if use_tls and port == 465:
        smtp = smtplib.SMTP_SSL(host, port, timeout=20, context=context)
    else:
        smtp = smtplib.SMTP(host, port, timeout=20)

    with smtp:
        smtp.ehlo()
        if use_tls and port != 465:
            smtp.starttls(context=context)
            smtp.ehlo()
        if username:
            smtp.login(username, password)
        smtp.send_message(message)

    print("SENT")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        print(f"SMTP fallback error: {error}", file=sys.stderr)
        sys.exit(1)
